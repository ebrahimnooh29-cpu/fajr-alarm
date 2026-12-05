using System;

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
        Easy = 0,     // جمع وطرح بسيط لرقمين (مثال: 18 + 14)
        Medium = 1,   // جمع/طرح أكبر أو ضرب بسيط (مثال: 7 × 8 + 9)
        Hard = 2      // معادلة مركبة (مثال: (14 + 12) × 4)
    }

    public static class SoundCatalog
    {
        // 5 نماذج مدمجة ومضخّمة الصوت + خيار ملف مخصص من الهاتف (رقم 5)
        public static readonly string[] BuiltInResourceNames =
        {
            "sound_qum_ya_akhi",     // 0: قم يا أخي الحماسي
            "sound_fajr_makkah",     // 1: أذان الفجر المكي
            "sound_makkah_mulla",    // 2: أذان الحرم المكي (علي ملا)
            "sound_alafasy",         // 3: أذان الشيخ مشاري العفاسي
            "sound_iron_siren"       // 4: الجرس الحديدي + صفارة الطوارئ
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
            PrayerId.Manual => "المنبه اليدوي",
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
