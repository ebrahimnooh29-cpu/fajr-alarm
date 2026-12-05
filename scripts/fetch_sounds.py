#!/usr/bin/env python3
import json
import math
import os
import struct
import subprocess
import urllib.parse
import urllib.request
import wave

RAW_DIR = os.path.join("Resources", "raw")
TMP_DIR = "/tmp/fajr_audio_fetch"
os.makedirs(RAW_DIR, exist_ok=True)
os.makedirs(TMP_DIR, exist_ok=True)

HEADERS = {"User-Agent": "FajrIronAlarmBuilder/3.0 (Android CI)"}


def http_get_json(url, timeout=25):
    req = urllib.request.Request(url, headers=HEADERS)
    with urllib.request.urlopen(req, timeout=timeout) as resp:
        return json.loads(resp.read().decode("utf-8", errors="ignore"))


def download_file(url, dest, timeout=45):
    print(f"  -> Downloading: {url}")
    req = urllib.request.Request(url, headers=HEADERS)
    with urllib.request.urlopen(req, timeout=timeout) as resp:
        ctype = (resp.headers.get("Content-Type") or "").lower()
        if "text/html" in ctype:
            raise ValueError(f"Got HTML instead of audio ({ctype})")
        data = resp.read()
        if len(data) < 12000:
            raise ValueError(f"Downloaded file too small ({len(data)} bytes)")
        with open(dest, "wb") as f:
            f.write(data)
    return dest


def fetch_from_archive_item(identifier, keywords=None, dest_path=None):
    meta_url = f"https://archive.org/metadata/{identifier}"
    meta = http_get_json(meta_url)
    files = meta.get("files", [])
    mp3s = []
    for f in files:
        name = f.get("name", "")
        if name.lower().endswith(".mp3"):
            size = int(f.get("size", 0) or 0)
            if 50000 <= size <= 15000000:
                mp3s.append((name, size))
    if not mp3s:
        raise ValueError(f"No MP3 files found in archive item {identifier}")

    chosen = None
    if keywords:
        for kw in keywords:
            kw_low = kw.lower()
            for name, size in mp3s:
                if kw_low in name.lower():
                    chosen = name
                    break
            if chosen:
                break
    if not chosen:
        # Prefer medium-sized clear MP3
        mp3s.sort(key=lambda x: abs(x[1] - 1200000))
        chosen = mp3s[0][0]

    encoded = urllib.parse.quote(chosen)
    dl_url = f"https://archive.org/download/{identifier}/{encoded}"
    return download_file(dl_url, dest_path)


def search_archive_and_fetch(query, keywords=None, dest_path=None):
    q = urllib.parse.quote(query)
    url = f"https://archive.org/advancedsearch.php?q={q}&fl[]=identifier&rows=10&page=1&output=json"
    data = http_get_json(url)
    docs = data.get("response", {}).get("docs", [])
    for doc in docs:
        ident = doc.get("identifier")
        if not ident:
            continue
        try:
            return fetch_from_archive_item(ident, keywords=keywords, dest_path=dest_path)
        except Exception as e:
            print(f"     Skipping {ident}: {e}")
    raise ValueError(f"No usable MP3 found for query: {query}")


def generate_loud_pcm_wav(path, mode="iron_siren", duration=8):
    sr = 44100
    n = sr * duration
    samples = []
    for i in range(n):
        t = i / sr
        if mode == "iron_siren":
            # Alternates brutal dual-bell strikes (0-4s) and piercing air-raid siren (4-8s)
            if (t % 8.0) < 4.0:
                strike = 1.0 if math.sin(2 * math.pi * 15.0 * t) > 0 else 0.2
                s = strike * (
                    0.42 * math.sin(2 * math.pi * 2450.0 * t)
                    + 0.36 * math.sin(2 * math.pi * 3150.0 * t)
                    + 0.22 * (1.0 if math.sin(2 * math.pi * 1225.0 * t) >= 0 else -1.0)
                )
            else:
                phase = 2 * math.pi * (2100.0 * t - (1250.0 / (2 * math.pi * 1.4)) * math.cos(2 * math.pi * 1.4 * t))
                s = math.tanh(math.sin(phase) * 2.8)
        elif mode == "wake_chime":
            # Energetic rising urgent alarm fanfare
            beat = t % 1.0
            freqs = [880.0, 1108.7, 1318.5, 1760.0]
            idx = int((t * 4) % 4)
            f0 = freqs[idx]
            env = 1.0 if beat < 0.85 else 0.2
            s = env * math.tanh((0.6 * math.sin(2 * math.pi * f0 * t) + 0.4 * math.sin(4 * math.pi * f0 * t)) * 2.0)
        else:
            # High-frequency emergency pulse
            cyc = t % 0.5
            on = (cyc < 0.14) or (0.20 < cyc < 0.34)
            if on:
                s = 0.55 * (1.0 if math.sin(2 * math.pi * 2800.0 * t) >= 0 else -1.0) + 0.45 * math.sin(2 * math.pi * 3550.0 * t)
            else:
                s = 0.0
        samples.append(int(max(-1.0, min(1.0, s)) * 32767))

    with wave.open(path, "w") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(sr)
        wf.writeframes(struct.pack("<" + "h" * len(samples), *samples))
    return path


def boost_and_encode_mp3(src_path, out_mp3_path, max_sec=95, boost_db=7):
    cmd = [
        "ffmpeg", "-y",
        "-i", src_path,
        "-t", str(max_sec),
        "-ac", "1",
        "-ar", "44100",
        "-b:a", "96k",
        "-af", f"highpass=f=85,dynaudnorm=f=150:g=15:p=0.95,volume={boost_db}dB,alimiter=limit=0.98",
        out_mp3_path
    ]
    subprocess.run(cmd, check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    size = os.path.getsize(out_mp3_path)
    if size < 8000:
        raise ValueError(f"Encoded MP3 too small: {size} bytes")
    print(f"  [OK] Built {out_mp3_path} ({size // 1024} KB)")


def build_sound(out_name, attempts, fallback_mode="wake_chime", boost_db=7):
    out_path = os.path.join(RAW_DIR, out_name)
    tmp_src = os.path.join(TMP_DIR, out_name + ".src")
    print(f"=== Preparing {out_name} ===")

    success = False
    for label, fn in attempts:
        try:
            print(f"  Trying source: {label}")
            fn(tmp_src)
            boost_and_encode_mp3(tmp_src, out_path, boost_db=boost_db)
            success = True
            break
        except Exception as e:
            print(f"  [WARN] Source '{label}' failed: {e}")

    if not success:
        print(f"  [FALLBACK] Generating high-volume built-in track ({fallback_mode})")
        wav_path = os.path.join(TMP_DIR, out_name + ".wav")
        generate_loud_pcm_wav(wav_path, mode=fallback_mode, duration=8)
        boost_and_encode_mp3(wav_path, out_path, max_sec=10, boost_db=5)


def main():
    # 1. صوت منبه "قم يا أخي" الحماسي
    build_sound(
        "sound_qum_ya_akhi.mp3",
        attempts=[
            ("Archive Search: قم يا أخي", lambda p: search_archive_and_fetch('("قم يا أخي" OR "قم يا اخي" OR "qum ya akhi") AND mediatype:audio', keywords=["قم", "qum", "fajr", "فجر"], dest_path=p)),
            ("Archive Search: منبه الفجر", lambda p: search_archive_and_fetch('("منبه الفجر" OR "حي على الفجر" OR "صلاة الفجر نشيد") AND mediatype:audio', keywords=["فجر", "fajr"], dest_path=p)),
            ("Archive Fallback: Fajr Adhan", lambda p: fetch_from_archive_item("90---azan---90---azan--many----sound----mp3---alazan", keywords=["fajr", "فجر"], dest_path=p)),
        ],
        fallback_mode="wake_chime",
        boost_db=8,
    )

    # 2. أذان الفجر المكي — الشيخ هاشم السقاف
    build_sound(
        "sound_fajr_makkah.mp3",
        attempts=[
            ("Archive: adhanalfajrhashimalsaqqaf", lambda p: fetch_from_archive_item("adhanalfajrhashimalsaqqaf", dest_path=p)),
            ("Archive Search: Fajr Makkah", lambda p: search_archive_and_fetch('("أذان الفجر" OR "adhan fajr makkah") AND mediatype:audio', keywords=["fajr", "makkah", "فجر"], dest_path=p)),
        ],
        fallback_mode="wake_chime",
        boost_db=8,
    )

    # 3. أذان الحرم المكي — الشيخ علي بن أحمد ملا
    build_sound(
        "sound_makkah_mulla.mp3",
        attempts=[
            ("IslamWeb: Ali Mulla Makkah", lambda p: download_file("https://audio.islamweb.net/audio/download_.php?audioid=3", p)),
            ("Archive: Athan_Mawsoa_mp3 (Makkah/Mulla)", lambda p: fetch_from_archive_item("Athan_Mawsoa_mp3", keywords=["mulla", "makkah", "مكة", "ملا", "الحرم"], dest_path=p)),
            ("Archive Search: Ali Mulla", lambda p: search_archive_and_fetch('("علي ملا" OR "ali mulla adhan") AND mediatype:audio', dest_path=p)),
        ],
        fallback_mode="pulse",
        boost_db=8,
    )

    # 4. أذان الشيخ مشاري العفاسي
    build_sound(
        "sound_alafasy.mp3",
        attempts=[
            ("Archive: 90 Azan (Afasy)", lambda p: fetch_from_archive_item("90---azan---90---azan--many----sound----mp3---alazan", keywords=["afasy", "alafasy", "العفاسي", "مشاري"], dest_path=p)),
            ("Archive: Athan_Mawsoa_mp3 (Afasy)", lambda p: fetch_from_archive_item("Athan_Mawsoa_mp3", keywords=["afasy", "alafasy", "العفاسي", "مشاري"], dest_path=p)),
            ("Archive Search: Mishary Alafasy Adhan", lambda p: search_archive_and_fetch('("أذان العفاسي" OR "alafasy adhan") AND mediatype:audio', dest_path=p)),
        ],
        fallback_mode="wake_chime",
        boost_db=8,
    )

    # 5. الجرس الحديدي العنيف + صفارة الطوارئ (توليد مباشر بأقصى حدة ووضوح)
    build_sound(
        "sound_iron_siren.mp3",
        attempts=[],
        fallback_mode="iron_siren",
        boost_db=6,
    )

    print("=== Summary of Resources/raw ===")
    for fn in sorted(os.listdir(RAW_DIR)):
        fp = os.path.join(RAW_DIR, fn)
        print(f"  * {fn}: {os.path.getsize(fp) // 1024} KB")


if __name__ == "__main__":
    main()
