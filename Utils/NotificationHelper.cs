using System;
using Android.App;
using Android.Content;
using Android.OS;
using FajrIronAlarm.Models;

namespace FajrIronAlarm.Utils
{
    public static class NotificationHelper
    {
        public const string ChannelIronAlarm = "FajrIronAlarm_Iron_V3";
        public const string ChannelNormalAdhan = "FajrIronAlarm_Adhan_V3";
        public const string ChannelSilentInfo = "FajrIronAlarm_Silent_V3";
        public const string ChannelPersistent = "FajrIronAlarm_Persistent_V3";

        public const int NotifIdPersistent = 8001;
        public const int NotifIdInfoBase = 8100;

        public static void EnsureChannels(Context ctx)
        {
            if (Build.VERSION.SdkInt < BuildVersionCodes.O) return;
            var nm = (NotificationManager?)ctx.GetSystemService(Context.NotificationService);
            if (nm == null) return;

            var iron = new NotificationChannel(ChannelIronAlarm, "المنبه الحديدي (تجاوز عدم الإزعاج)", NotificationImportance.High)
            {
                Description = "منبه صلاة الفجر القسري ذو الأولوية القصوى"
            };
            iron.SetBypassDnd(true);
            iron.EnableVibration(true);
            iron.LockscreenVisibility = NotificationVisibility.Public;
            nm.CreateNotificationChannel(iron);

            var adhan = new NotificationChannel(ChannelNormalAdhan, "تنبيهات الأذان", NotificationImportance.High)
            {
                Description = "تنبيهات الأذان للصلوات الخمس"
            };
            adhan.EnableVibration(true);
            adhan.LockscreenVisibility = NotificationVisibility.Public;
            nm.CreateNotificationChannel(adhan);

            var silent = new NotificationChannel(ChannelSilentInfo, "الإشعارات الصامتة والتمهيدية", NotificationImportance.Default)
            {
                Description = "إشعارات دخول الوقت الصامتة وتنبيهات ما قبل الأذان والإقامة"
            };
            silent.SetSound(null, null);
            nm.CreateNotificationChannel(silent);

            var persistent = new NotificationChannel(ChannelPersistent, "الشريط الثابت للصلاة القادمة", NotificationImportance.Low)
            {
                Description = "يعرض وقت الصلاة القادمة والتاريخ الهجري في شريط الإشعارات"
            };
            persistent.SetSound(null, null);
            persistent.SetShowBadge(false);
            nm.CreateNotificationChannel(persistent);
        }

        public static void ShowSimpleNotification(Context ctx, int id, string title, string text)
        {
            EnsureChannels(ctx);
            var nm = (NotificationManager?)ctx.GetSystemService(Context.NotificationService);
            if (nm == null) return;

            var intent = new Intent(ctx, typeof(MainActivity));
            var pi = PendingIntent.GetActivity(ctx, id, intent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

            var builder = new Notification.Builder(ctx, ChannelSilentInfo)
                .SetContentTitle(title)!
                .SetContentText(text)!
                .SetSmallIcon(Resource.Drawable.ic_notif_icon)!
                .SetAutoCancel(true)!
                .SetContentIntent(pi)!;

            nm.Notify(id, builder.Build());
        }

        public static void UpdatePersistentNotification(Context ctx)
        {
            EnsureChannels(ctx);
            var nm = (NotificationManager?)ctx.GetSystemService(Context.NotificationService);
            if (nm == null) return;

            if (!AppPrefs.IsPersistentNotifEnabled(ctx))
            {
                nm.Cancel(NotifIdPersistent);
                return;
            }

            DateTime now = DateTime.Now;
            double lat = AppPrefs.GetLatitude(ctx);
            double lng = AppPrefs.GetLongitude(ctx);
            double tz = TimeZoneInfo.Local.GetUtcOffset(now).TotalHours;
            var method = AppPrefs.GetCalcMethod(ctx);
            int asr = AppPrefs.GetAsrSchool(ctx);

            var times = PrayerTimesCalculator.Calculate(now, lat, lng, tz, method, asr);
            var (nextId, nextTime) = FindNextPrayer(ctx, times, now, lat, lng, tz, method, asr);

            string hijri = HijriDateHelper.GetFormattedHijriDate(now, AppPrefs.GetHijriOffset(ctx));
            TimeSpan diff = nextTime - now;
            string remaining = $"{(int)diff.TotalHours} س و {diff.Minutes} د";

            var intent = new Intent(ctx, typeof(MainActivity));
            var pi = PendingIntent.GetActivity(ctx, NotifIdPersistent, intent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

            var builder = new Notification.Builder(ctx, ChannelPersistent)
                .SetContentTitle($"القادمة: {PrayerMeta.GetArabicName(nextId)} الساعة {nextTime:hh:mm tt}")!
                .SetContentText($"المتبقي {remaining} • {hijri}")!
                .SetSmallIcon(Resource.Drawable.ic_notif_icon)!
                .SetOngoing(true)!
                .SetOnlyAlertOnce(true)!
                .SetContentIntent(pi)!;

            nm.Notify(NotifIdPersistent, builder.Build());
        }

        public static (PrayerId nextId, DateTime nextTime) FindNextPrayer(
            Context ctx, DailyPrayerTimes today, DateTime now, double lat, double lng, double tz, CalcMethod method, int asr)
        {
            foreach (var p in PrayerMeta.MainFive)
            {
                DateTime t = today.GetTime(p).AddMinutes(AppPrefs.GetPrayerOffsetMinutes(ctx, p));
                if (t > now) return (p, t);
            }
            var tomorrow = PrayerTimesCalculator.Calculate(now.AddDays(1), lat, lng, tz, method, asr);
            return (PrayerId.Fajr, tomorrow.Fajr.AddMinutes(AppPrefs.GetPrayerOffsetMinutes(ctx, PrayerId.Fajr)));
        }
    }
}
