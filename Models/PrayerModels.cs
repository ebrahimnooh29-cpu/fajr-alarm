using System;
using System.Collections.Generic;

namespace FajrIronAlarm.Models
{
    public enum PrayerId
    {
        Fajr = 0,
        Dhuhr = 1,
        Asr = 2,
        Maghrib = 3,
        Isha = 4,
        LastThird = 5,
        Manual = 6
    }

    public enum AlertMode
    {
        Disabled = 0,
        SilentNotification = 1,
        NormalAdhan = 2,
        IronAlarm = 3
    }

    public enum CalcMethod
    {
        MuslimWorldLeague = 0,
        UmmAlQura = 1,
        Egyptian = 2,
        Karachi = 3
    }

    public enum MathDifficulty
    {
        Easy = 0,
        Medium = 1,
        Hard = 2
    }

    public class CityPreset
    {
        public string Name { get; }
        public double Latitude { get; }
        public double Longitude { get; }
        public CalcMethod RecommendedMethod { get; }

        public CityPreset(string name, double lat, double lng, CalcMethod method = CalcMethod.MuslimWorldLeague)
        {
            Name = name;
            Latitude = lat;
            Longitude = lng;
            RecommendedMethod = method;
        }
    }

    public class ExtraAlarmItem
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
        public string Label { get; set; } = "منبه إضافي";
        public int Hour { get; set; } = 5;
        public int Minute { get; set; } = 0;
        public bool Enabled { get; set; } = true;
        public bool IsIronMode { get; set; } = true;
        // Bitmask: bit 0=Sun, 1=Mon, 2=Tue, 3=Wed, 4=Thu, 5=Fri, 6=Sat. 0 = Once (كل يوم/مرة)
        public int DaysMask { get; set; } = 127;
    }

    public static class CityCatalog
    {
        public static readonly CityPreset[] Presets =
        {
            new CityPreset("إب — اليمن", 13.9759, 44.1709, CalcMethod.MuslimWorldLeague),
            new CityPreset("صنعاء — اليمن", 15.3694, 44.1910, CalcMethod.MuslimWorldLeague),
            new CityPreset("عدن — اليمن", 12.7855, 45.0187, CalcMethod.MuslimWorldLeague),
            new CityPreset("تعز — اليمن", 13.5789, 44.0219, CalcMethod.MuslimWorldLeague),
            new CityPreset("الحديدة — اليمن", 14.7978, 42.9545, CalcMethod.MuslimWorldLeague),
            new CityPreset("المكلا (حضرموت) — اليمن", 14.5425, 49.1242, CalcMethod.MuslimWorldLeague),
            new CityPreset("ذمار — اليمن", 14.5426, 44.4051, CalcMethod.MuslimWorldLeague),
            new CityPreset("مأرب — اليمن", 15.4620, 45.3260, CalcMethod.MuslimWorldLeague),
            new CityPreset("مكة المكرمة — السعودية", 21.4225, 39.8262, CalcMethod.UmmAlQura),
            new CityPreset("المدينة المنورة — السعودية", 24.4672, 39.6024, CalcMethod.UmmAlQura),
            new CityPreset("الرياض — السعودية", 24.7136, 46.6753, CalcMethod.UmmAlQura),
            new CityPreset("القاهرة — مصر", 30.0444, 31.2357, CalcMethod.Egyptian),
            new CityPreset("القدس — فلسطين", 31.7683, 35.2137, CalcMethod.MuslimWorldLeague),
            new CityPreset("عمّان — الأردن", 31.9454, 35.9284, CalcMethod.MuslimWorldLeague),
            new CityPreset("دبي — الإمارات", 25.2048, 55.2708, CalcMethod.UmmAlQura)
        };
    }

    public static class DhikrChallengeCatalog
    {
        public static readonly string[] Phrases =
        {
            "الصلاة خير من النوم",
            "الحمد لله الذي أحيانا",
            "أستغفر الله العظيم",
            "لا إله إلا الله",
            "سبحان الله وبحمده",
            "توكلت على الله"
        };

        public static string NormalizeArabic(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            return s.Trim()
                .Replace("أ", "ا").Replace("إ", "ا").Replace("آ", "ا")
                .Replace("ى", "ي").Replace("ة", "ه")
                .Replace("َ", "").Replace("ُ", "").Replace("ِ", "")
                .Replace("ّ", "").Replace("ْ", "").Replace("ً", "")
                .Replace("ٌ", "").Replace("ٍ", "");
        }
    }

    public static class SoundCatalog
    {
        public static readonly string[] BuiltInResourceNames =
        {
            "sound_qum_ya_akhi",
            "sound_fajr_makkah",
            "sound_makkah_mulla",
            "sound_alafasy",
            "sound_iron_siren"
        };

        public static readonly string[] SoundLabels =
        {
            "📢 منبه «قم يا أخي» الحماسي (مدمج • عالٍ)",
            "🌅 أذان الفجر المكي — هاشم السقاف (مدمج • عالٍ)",
            "🕋 أذان الحرم المكي — علي ملا (مدمج • عالٍ)",
            "🎙️ أذان الشيخ مشاري العفاسي (مدمج • عالٍ)",
            "🚨 الجرس الحديدي العنيف + صفارة الطوارئ (مدمج)",
            "📂 ملف صوتي مخصص (MP3 من ذاكرة الهاتف)"
        };

        public const int CustomFileIndex = 5;
        public const int IronSirenIndex = 4;
    }

    public class DailyPrayerTimes
    {
        public DateTime Fajr { get; set; }
        public DateTime Sunrise { get; set; }
        public DateTime Dhuhr { get; set; }
        public DateTime Asr { get; set; }
        public DateTime Maghrib { get; set; }
        public DateTime Isha { get; set; }
        public DateTime LastThirdOfNight { get; set; }

        public DateTime GetTime(PrayerId id) => id switch
        {
            PrayerId.Fajr => Fajr,
            PrayerId.Dhuhr => Dhuhr,
            PrayerId.Asr => Asr,
            PrayerId.Maghrib => Maghrib,
            PrayerId.Isha => Isha,
            PrayerId.LastThird => LastThirdOfNight,
            _ => Fajr
        };
    }

    public static class PrayerMeta
    {
        public static readonly PrayerId[] MainFive =
        {
            PrayerId.Fajr, PrayerId.Dhuhr, PrayerId.Asr, PrayerId.Maghrib, PrayerId.Isha
        };

        public static readonly PrayerId[] AllSchedulable =
        {
            PrayerId.Fajr, PrayerId.Dhuhr, PrayerId.Asr, PrayerId.Maghrib, PrayerId.Isha,
            PrayerId.LastThird, PrayerId.Manual
        };

        public static string GetArabicName(PrayerId id) => id switch
        {
            PrayerId.Fajr => "صلاة الفجر",
            PrayerId.Dhuhr => "صلاة الظهر",
            PrayerId.Asr => "صلاة العصر",
            PrayerId.Maghrib => "صلاة المغرب",
            PrayerId.Isha => "صلاة العشاء",
            PrayerId.LastThird => "قيام الليل (الثلث الأخير)",
            PrayerId.Manual => "المنبه اليدوي الأساسي",
            _ => "الصلاة"
        };

        public static string GetAlertModeLabel(AlertMode mode) => mode switch
        {
            AlertMode.Disabled => "معطّل 🔇",
            AlertMode.SilentNotification => "إشعار صامت فقط 🔔",
            AlertMode.NormalAdhan => "صوت (آذان) + إشعار 🕌",
            AlertMode.IronAlarm => "منبه حديدي قسري 🔥",
            _ => "معطّل"
        };

        public static int GetDefaultIqamahMinutes(PrayerId id) => id switch
        {
            PrayerId.Fajr => 25,
            PrayerId.Dhuhr => 15,
            PrayerId.Asr => 15,
            PrayerId.Maghrib => 10,
            PrayerId.Isha => 15,
            _ => 0
        };
    }

    public static class AzkarData
    {
        public const string WakeupAndAdhanAzkar =
            "🌅 دعاء الاستيقاظ من النوم:\n" +
            "«الحمدُ لله الذي أحيانا بعد ما أماتنا وإليه النشور».\n\n" +
            "«لا إله إلا الله وحده لا شريك له، له الملك وله الحمد وهو على كل شيء قدير، سبحان الله، والحمد لله، ولا إله إلا الله، والله أكبر، ولا حول ولا قوة إلا بالله العلي العظيم، رب اغفر لي».\n\n" +
            "🕌 دعاء ما بعد الأذان:\n" +
            "«اللهم ربَّ هذه الدعوةِ التامّةِ، والصلاةِ القائمةِ، آتِ محمداً الوسيلةَ والفضيلةَ، وابعثه مقاماً محموداً الذي وعدتَه».\n\n" +
            "✨ من أذكار الصباح:\n" +
            "«اللهم بك أصبحنا وبك أمسينا، وبك نحيا وبك نموت وإليك النشور».\n" +
            "«أصبحنا على فطرة الإسلام، وعلى كلمة الإخلاص، وعلى دين نبينا محمد ﷺ، وعلى ملة أبينا إبراهيم حنيفاً مسلماً وما كان من المشركين».";
    }
}
