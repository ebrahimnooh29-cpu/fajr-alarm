using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Android.Content;
using FajrIronAlarm.Models;

namespace FajrIronAlarm.Utils
{
    public static class AppPrefs
    {
        private const string PrefName = "FajrIronAlarmV4Prefs";

        public static ISharedPreferences Get(Context ctx)
        {
            Context storageCtx = Android.OS.Build.VERSION.SdkInt >= Android.OS.BuildVersionCodes.N
                ? ctx.CreateDeviceProtectedStorageContext()!
                : ctx;
            return storageCtx.GetSharedPreferences(PrefName, FileCreationMode.Private)!;
        }

        // إعدادات كل صلاة على حدة
        public static AlertMode GetPrayerAlertMode(Context ctx, PrayerId id)
        {
            int def = id switch
            {
                PrayerId.Fajr => (int)AlertMode.IronAlarm,
                PrayerId.Dhuhr => (int)AlertMode.NormalAdhan,
                PrayerId.Asr => (int)AlertMode.NormalAdhan,
                PrayerId.Maghrib => (int)AlertMode.NormalAdhan,
                PrayerId.Isha => (int)AlertMode.NormalAdhan,
                PrayerId.LastThird => (int)AlertMode.Disabled,
                PrayerId.Manual => (int)AlertMode.IronAlarm,
                _ => (int)AlertMode.Disabled
            };
            return (AlertMode)Get(ctx).GetInt($"p_{(int)id}_mode", def);
        }

        public static void SetPrayerAlertMode(Context ctx, PrayerId id, AlertMode mode) =>
            Get(ctx).Edit()!.PutInt($"p_{(int)id}_mode", (int)mode)!.Commit();

        public static int GetPrayerOffsetMinutes(Context ctx, PrayerId id) =>
            Get(ctx).GetInt($"p_{(int)id}_offset", 0);

        public static void SetPrayerOffsetMinutes(Context ctx, PrayerId id, int min) =>
            Get(ctx).Edit()!.PutInt($"p_{(int)id}_offset", min)!.Commit();

        public static bool IsPreAdhanEnabled(Context ctx, PrayerId id) =>
            Get(ctx).GetBoolean($"p_{(int)id}_pre_en", id == PrayerId.Fajr);

        public static void SetPreAdhanEnabled(Context ctx, PrayerId id, bool val) =>
            Get(ctx).Edit()!.PutBoolean($"p_{(int)id}_pre_en", val)!.Commit();

        public static int GetPreAdhanMinutes(Context ctx, PrayerId id) =>
            Get(ctx).GetInt($"p_{(int)id}_pre_min", 15);

        public static void SetPreAdhanMinutes(Context ctx, PrayerId id, int min) =>
            Get(ctx).Edit()!.PutInt($"p_{(int)id}_pre_min", min)!.Commit();

        public static bool IsIqamahEnabled(Context ctx, PrayerId id) =>
            Get(ctx).GetBoolean($"p_{(int)id}_iqamah_en", false);

        public static void SetIqamahEnabled(Context ctx, PrayerId id, bool val) =>
            Get(ctx).Edit()!.PutBoolean($"p_{(int)id}_iqamah_en", val)!.Commit();

        public static int GetIqamahMinutes(Context ctx, PrayerId id) =>
            Get(ctx).GetInt($"p_{(int)id}_iqamah_min", PrayerMeta.GetDefaultIqamahMinutes(id));

        public static void SetIqamahMinutes(Context ctx, PrayerId id, int min) =>
            Get(ctx).Edit()!.PutInt($"p_{(int)id}_iqamah_min", min)!.Commit();

        public static int GetPrayerSoundType(Context ctx, PrayerId id) =>
            Get(ctx).GetInt($"p_{(int)id}_sound_type", -1);

        public static void SetPrayerSoundType(Context ctx, PrayerId id, int type) =>
            Get(ctx).Edit()!.PutInt($"p_{(int)id}_sound_type", type)!.Commit();

        public static string GetPrayerCustomAudioUri(Context ctx, PrayerId id) =>
            Get(ctx).GetString($"p_{(int)id}_audio_uri", "") ?? "";

        public static void SetPrayerCustomAudioUri(Context ctx, PrayerId id, string uri) =>
            Get(ctx).Edit()!.PutString($"p_{(int)id}_audio_uri", uri)!.Commit();

        // المنبه اليدوي الأساسي وأيام الأسبوع
        public static int GetManualHour(Context ctx) => Get(ctx).GetInt("manual_hour", 4);
        public static void SetManualHour(Context ctx, int val) => Get(ctx).Edit()!.PutInt("manual_hour", val)!.Commit();

        public static int GetManualMinute(Context ctx) => Get(ctx).GetInt("manual_minute", 30);
        public static void SetManualMinute(Context ctx, int val) => Get(ctx).Edit()!.PutInt("manual_minute", val)!.Commit();

        public static int GetManualDaysMask(Context ctx) => Get(ctx).GetInt("manual_days_mask", 127);
        public static void SetManualDaysMask(Context ctx, int mask) => Get(ctx).Edit()!.PutInt("manual_days_mask", mask)!.Commit();

        // المنبهات اليدوية الإضافية المتعددة
        public static List<ExtraAlarmItem> GetExtraAlarms(Context ctx)
        {
            string json = Get(ctx).GetString("extra_alarms_json", "[]") ?? "[]";
            try
            {
                return JsonSerializer.Deserialize<List<ExtraAlarmItem>>(json) ?? new List<ExtraAlarmItem>();
            }
            catch
            {
                return new List<ExtraAlarmItem>();
            }
        }

        public static void SaveExtraAlarms(Context ctx, List<ExtraAlarmItem> list)
        {
            string json = JsonSerializer.Serialize(list);
            Get(ctx).Edit()!.PutString("extra_alarms_json", json)!.Commit();
        }

        // وضع رمضان: السحور والإمساك
        public static bool IsRamadanSuhoorEnabled(Context ctx) => Get(ctx).GetBoolean("ramadan_suhoor_en", false);
        public static void SetRamadanSuhoorEnabled(Context ctx, bool val) => Get(ctx).Edit()!.PutBoolean("ramadan_suhoor_en", val)!.Commit();

        public static int GetSuhoorMinutesBeforeFajr(Context ctx) => Get(ctx).GetInt("ramadan_suhoor_min", 50);
        public static void SetSuhoorMinutesBeforeFajr(Context ctx, int val) => Get(ctx).Edit()!.PutInt("ramadan_suhoor_min", val)!.Commit();

        public static bool IsRamadanImsakEnabled(Context ctx) => Get(ctx).GetBoolean("ramadan_imsak_en", false);
        public static void SetRamadanImsakEnabled(Context ctx, bool val) => Get(ctx).Edit()!.PutBoolean("ramadan_imsak_en", val)!.Commit();

        public static int GetImsakMinutesBeforeFajr(Context ctx) => Get(ctx).GetInt("ramadan_imsak_min", 10);
        public static void SetImsakMinutesBeforeFajr(Context ctx, int val) => Get(ctx).Edit()!.PutInt("ramadan_imsak_min", val)!.Commit();

        // الموقع والحساب والتاريخ الهجري
        public static double GetLatitude(Context ctx) =>
            double.Parse(Get(ctx).GetString("lat", "13.9759")!, CultureInfo.InvariantCulture);

        public static void SetLatitude(Context ctx, double val) =>
            Get(ctx).Edit()!.PutString("lat", val.ToString(CultureInfo.InvariantCulture))!.Commit();

        public static double GetLongitude(Context ctx) =>
            double.Parse(Get(ctx).GetString("lng", "44.1709")!, CultureInfo.InvariantCulture);

        public static void SetLongitude(Context ctx, double val) =>
            Get(ctx).Edit()!.PutString("lng", val.ToString(CultureInfo.InvariantCulture))!.Commit();

        public static CalcMethod GetCalcMethod(Context ctx) =>
            (CalcMethod)Get(ctx).GetInt("calc_method", (int)CalcMethod.MuslimWorldLeague);

        public static void SetCalcMethod(Context ctx, CalcMethod method) =>
            Get(ctx).Edit()!.PutInt("calc_method", (int)method)!.Commit();

        public static int GetAsrSchool(Context ctx) => Get(ctx).GetInt("asr_school", 0);
        public static void SetAsrSchool(Context ctx, int school) => Get(ctx).Edit()!.PutInt("asr_school", school)!.Commit();

        public static int GetHijriOffset(Context ctx) => Get(ctx).GetInt("hijri_offset", 0);
        public static void SetHijriOffset(Context ctx, int offset) => Get(ctx).Edit()!.PutInt("hijri_offset", offset)!.Commit();

        // الصوتيات
        public static int GetDefaultFajrSoundType(Context ctx) => Get(ctx).GetInt("def_fajr_sound", 0);
        public static void SetDefaultFajrSoundType(Context ctx, int val) => Get(ctx).Edit()!.PutInt("def_fajr_sound", val)!.Commit();

        public static string GetDefaultFajrAudioUri(Context ctx) => Get(ctx).GetString("def_fajr_uri", "") ?? "";
        public static void SetDefaultFajrAudioUri(Context ctx, string uri) => Get(ctx).Edit()!.PutString("def_fajr_uri", uri)!.Commit();

        public static int GetDefaultOtherSoundType(Context ctx) => Get(ctx).GetInt("def_other_sound", 2);
        public static void SetDefaultOtherSoundType(Context ctx, int val) => Get(ctx).Edit()!.PutInt("def_other_sound", val)!.Commit();

        public static string GetDefaultOtherAudioUri(Context ctx) => Get(ctx).GetString("def_other_uri", "") ?? "";
        public static void SetDefaultOtherAudioUri(Context ctx, string uri) => Get(ctx).Edit()!.PutString("def_other_uri", uri)!.Commit();

        public static int GetForcedVolumePercent(Context ctx) => Get(ctx).GetInt("forced_vol_pct", 100);
        public static void SetForcedVolumePercent(Context ctx, int pct) => Get(ctx).Edit()!.PutInt("forced_vol_pct", pct)!.Commit();

        public static bool IsLoudnessBoosterEnabled(Context ctx) => Get(ctx).GetBoolean("loudness_boost", true);
        public static void SetLoudnessBoosterEnabled(Context ctx, bool val) => Get(ctx).Edit()!.PutBoolean("loudness_boost", val)!.Commit();

        public static bool IsVolumeButtonsLocked(Context ctx) => Get(ctx).GetBoolean("lock_vol_buttons", true);
        public static void SetVolumeButtonsLocked(Context ctx, bool val) => Get(ctx).Edit()!.PutBoolean("lock_vol_buttons", val)!.Commit();

        public static bool IsAudioEscalationEnabled(Context ctx) => Get(ctx).GetBoolean("audio_escalation", true);
        public static void SetAudioEscalationEnabled(Context ctx, bool val) => Get(ctx).Edit()!.PutBoolean("audio_escalation", val)!.Commit();

        public static int GetEscalationSeconds(Context ctx) => Get(ctx).GetInt("escalation_sec", 45);
        public static void SetEscalationSeconds(Context ctx, int sec) => Get(ctx).Edit()!.PutInt("escalation_sec", sec)!.Commit();

        // التحديات (بما فيها تحدي كتابة ذكر الاستيقاظ)
        public static bool IsMathChallengeEnabled(Context ctx) => Get(ctx).GetBoolean("math_challenge", true);
        public static void SetMathChallengeEnabled(Context ctx, bool val) => Get(ctx).Edit()!.PutBoolean("math_challenge", val)!.Commit();

        public static MathDifficulty GetMathDifficulty(Context ctx) =>
            (MathDifficulty)Get(ctx).GetInt("math_difficulty", (int)MathDifficulty.Easy);

        public static void SetMathDifficulty(Context ctx, MathDifficulty diff) =>
            Get(ctx).Edit()!.PutInt("math_difficulty", (int)diff)!.Commit();

        public static int GetMathCount(Context ctx) => Get(ctx).GetInt("math_count", 3);
        public static void SetMathCount(Context ctx, int val) => Get(ctx).Edit()!.PutInt("math_count", val)!.Commit();

        public static bool IsDhikrChallengeEnabled(Context ctx) => Get(ctx).GetBoolean("dhikr_challenge", false);
        public static void SetDhikrChallengeEnabled(Context ctx, bool val) => Get(ctx).Edit()!.PutBoolean("dhikr_challenge", val)!.Commit();

        public static bool IsShakeChallengeEnabled(Context ctx) => Get(ctx).GetBoolean("shake_challenge", true);
        public static void SetShakeChallengeEnabled(Context ctx, bool val) => Get(ctx).Edit()!.PutBoolean("shake_challenge", val)!.Commit();

        public static int GetShakeTarget(Context ctx) => Get(ctx).GetInt("shake_target", 30);
        public static void SetShakeTarget(Context ctx, int val) => Get(ctx).Edit()!.PutInt("shake_target", val)!.Commit();

        public static bool IsStepsChallengeEnabled(Context ctx) => Get(ctx).GetBoolean("steps_challenge", false);
        public static void SetStepsChallengeEnabled(Context ctx, bool val) => Get(ctx).Edit()!.PutBoolean("steps_challenge", val)!.Commit();

        public static int GetStepsTarget(Context ctx) => Get(ctx).GetInt("steps_target", 20);
        public static void SetStepsTarget(Context ctx, int val) => Get(ctx).Edit()!.PutInt("steps_target", val)!.Commit();

        public static bool IsQrChallengeEnabled(Context ctx) => Get(ctx).GetBoolean("qr_challenge", false);
        public static void SetQrChallengeEnabled(Context ctx, bool val) => Get(ctx).Edit()!.PutBoolean("qr_challenge", val)!.Commit();

        public static string GetSavedQrCode(Context ctx) => Get(ctx).GetString("saved_qr_code", "FAJR_WAKEUP_2026") ?? "FAJR_WAKEUP_2026";
        public static void SetSavedQrCode(Context ctx, string code) => Get(ctx).Edit()!.PutString("saved_qr_code", code)!.Commit();

        public static bool IsFlashStrobeEnabled(Context ctx) => Get(ctx).GetBoolean("flash_strobe", true);
        public static void SetFlashStrobeEnabled(Context ctx, bool val) => Get(ctx).Edit()!.PutBoolean("flash_strobe", val)!.Commit();

        public static bool IsAntiPowerOffEnabled(Context ctx) => Get(ctx).GetBoolean("anti_poweroff", true);
        public static void SetAntiPowerOffEnabled(Context ctx, bool val) => Get(ctx).Edit()!.PutBoolean("anti_poweroff", val)!.Commit();

        public static bool IsWakeupCheckEnabled(Context ctx) => Get(ctx).GetBoolean("wakeup_check", true);
        public static void SetWakeupCheckEnabled(Context ctx, bool val) => Get(ctx).Edit()!.PutBoolean("wakeup_check", val)!.Commit();

        public static bool IsAntiKillEnabled(Context ctx) => Get(ctx).GetBoolean("anti_kill", true);
        public static void SetAntiKillEnabled(Context ctx, bool val) => Get(ctx).Edit()!.PutBoolean("anti_kill", val)!.Commit();

        // ميزات إضافية
        public static bool IsPersistentNotifEnabled(Context ctx) => Get(ctx).GetBoolean("persistent_notif", true);
        public static void SetPersistentNotifEnabled(Context ctx, bool val) => Get(ctx).Edit()!.PutBoolean("persistent_notif", val)!.Commit();

        public static bool IsMosqueAutoSilentEnabled(Context ctx) => Get(ctx).GetBoolean("mosque_silent", false);
        public static void SetMosqueAutoSilentEnabled(Context ctx, bool val) => Get(ctx).Edit()!.PutBoolean("mosque_silent", val)!.Commit();

        public static int GetMosqueSilentDurationMin(Context ctx) => Get(ctx).GetInt("mosque_silent_min", 20);
        public static void SetMosqueSilentDurationMin(Context ctx, int val) => Get(ctx).Edit()!.PutInt("mosque_silent_min", val)!.Commit();

        public static bool IsPostAlarmAzkarEnabled(Context ctx) => Get(ctx).GetBoolean("post_azkar", true);
        public static void SetPostAlarmAzkarEnabled(Context ctx, bool val) => Get(ctx).Edit()!.PutBoolean("post_azkar", val)!.Commit();

        // سجل الالتزام بصلاة الفجر
        public static int GetFajrStreak(Context ctx) => Get(ctx).GetInt("fajr_streak", 0);
        public static int GetBestFajrStreak(Context ctx) => Get(ctx).GetInt("fajr_best_streak", 0);
        public static int GetTotalFajrCount(Context ctx) => Get(ctx).GetInt("fajr_total_count", 0);
        public static string GetLastFajrSuccessDate(Context ctx) => Get(ctx).GetString("fajr_last_date", "") ?? "";

        public static void RecordFajrSuccess(Context ctx)
        {
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            string last = GetLastFajrSuccessDate(ctx);
            if (last == today) return;

            string yesterday = DateTime.Now.AddDays(-1).ToString("yyyy-MM-dd");
            int streak = (last == yesterday) ? GetFajrStreak(ctx) + 1 : 1;
            int best = Math.Max(streak, GetBestFajrStreak(ctx));
            int total = GetTotalFajrCount(ctx) + 1;

            var ed = Get(ctx).Edit()!;
            ed.PutInt("fajr_streak", streak);
            ed.PutInt("fajr_best_streak", best);
            ed.PutInt("fajr_total_count", total);
            ed.PutString("fajr_last_date", today);
            ed.Commit();
        }

        // حالة الرنين النشط
        public static bool IsAlarmCurrentlyRinging(Context ctx) => Get(ctx).GetBoolean("is_ringing_now", false);
        public static void SetAlarmCurrentlyRinging(Context ctx, bool val) => Get(ctx).Edit()!.PutBoolean("is_ringing_now", val)!.Commit();

        public static int GetActiveRingingPrayerId(Context ctx) => Get(ctx).GetInt("active_ring_prayer", 0);
        public static void SetActiveRingingPrayerId(Context ctx, int id) => Get(ctx).Edit()!.PutInt("active_ring_prayer", id)!.Commit();

        public static bool IsActiveRingingIronMode(Context ctx) => Get(ctx).GetBoolean("active_ring_iron", true);
        public static void SetActiveRingingIronMode(Context ctx, bool val) => Get(ctx).Edit()!.PutBoolean("active_ring_iron", val)!.Commit();

        // تصدير واستيراد نسخة احتياطية كاملة بصيغة JSON
        public static string ExportBackupJson(Context ctx)
        {
            var dict = new Dictionary<string, object?>();
            var all = Get(ctx).All;
            if (all != null)
            {
                foreach (var kv in all)
                {
                    if (kv.Key == "is_ringing_now") continue;
                    dict[kv.Key] = kv.Value;
                }
            }
            return JsonSerializer.Serialize(dict, new JsonSerializerOptions { WriteIndented = true });
        }

        public static int ImportBackupJson(Context ctx, string json)
        {
            using var doc = JsonDocument.Parse(json);
            var ed = Get(ctx).Edit()!;
            int count = 0;
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Name == "is_ringing_now") continue;
                switch (prop.Value.ValueKind)
                {
                    case JsonValueKind.True:
                        ed.PutBoolean(prop.Name, true);
                        count++;
                        break;
                    case JsonValueKind.False:
                        ed.PutBoolean(prop.Name, false);
                        count++;
                        break;
                    case JsonValueKind.Number:
                        if (prop.Value.TryGetInt32(out int iv)) { ed.PutInt(prop.Name, iv); count++; }
                        else if (prop.Value.TryGetInt64(out long lv)) { ed.PutLong(prop.Name, lv); count++; }
                        break;
                    case JsonValueKind.String:
                        ed.PutString(prop.Name, prop.Value.GetString() ?? "");
                        count++;
                        break;
                }
            }
            ed.Commit();
            return count;
        }
    }
}
