using System;
using Android.App;
using Android.Content;
using FajrIronAlarm.Models;
using FajrIronAlarm.Widgets;

namespace FajrIronAlarm.Utils
{
    public static class AlarmScheduler
    {
        public const int BaseMain = 1000;
        public const int BasePre = 2000;
        public const int BaseIqamah = 3000;
        public const int ReqWakeupCheck = 4001;
        public const int ReqMosqueSilentEnd = 4002;
        public const int ReqRamadanSuhoor = 4010;
        public const int ReqRamadanImsak = 4011;
        public const int BaseExtraAlarms = 5000;

        public static void ScheduleAll(Context ctx)
        {
            DateTime now = DateTime.Now;
            double lat = AppPrefs.GetLatitude(ctx);
            double lng = AppPrefs.GetLongitude(ctx);
            double tz = TimeZoneInfo.Local.GetUtcOffset(now).TotalHours;
            var method = AppPrefs.GetCalcMethod(ctx);
            int asr = AppPrefs.GetAsrSchool(ctx);

            var today = PrayerTimesCalculator.Calculate(now, lat, lng, tz, method, asr);
            var tomorrow = PrayerTimesCalculator.Calculate(now.AddDays(1), lat, lng, tz, method, asr);

            foreach (var pid in PrayerMeta.AllSchedulable)
            {
                int idx = (int)pid;
                CancelCode(ctx, BaseMain + idx);
                CancelCode(ctx, BasePre + idx);
                CancelCode(ctx, BaseIqamah + idx);

                var mode = AppPrefs.GetPrayerAlertMode(ctx, pid);
                int offset = AppPrefs.GetPrayerOffsetMinutes(ctx, pid);

                DateTime target;
                if (pid == PrayerId.Manual)
                {
                    target = FindNextMatchingWeekday(now, AppPrefs.GetManualHour(ctx), AppPrefs.GetManualMinute(ctx), AppPrefs.GetManualDaysMask(ctx));
                }
                else
                {
                    target = today.GetTime(pid).AddMinutes(offset);
                    if (target <= now.AddSeconds(5))
                        target = tomorrow.GetTime(pid).AddMinutes(offset);
                }

                if (mode != AlertMode.Disabled)
                {
                    SetExact(ctx, BaseMain + idx, target, "MAIN_PRAYER", pid);
                }

                if (pid != PrayerId.Manual && AppPrefs.IsPreAdhanEnabled(ctx, pid))
                {
                    int preMin = AppPrefs.GetPreAdhanMinutes(ctx, pid);
                    DateTime preTime = today.GetTime(pid).AddMinutes(offset - preMin);
                    if (preTime <= now.AddSeconds(5))
                        preTime = tomorrow.GetTime(pid).AddMinutes(offset - preMin);
                    SetExact(ctx, BasePre + idx, preTime, "PRE_ADHAN", pid);
                }

                bool isMainFive = idx >= 0 && idx <= 4;
                if (isMainFive && (AppPrefs.IsIqamahEnabled(ctx, pid) || AppPrefs.IsMosqueAutoSilentEnabled(ctx)))
                {
                    int iqMin = AppPrefs.GetIqamahMinutes(ctx, pid);
                    DateTime iqTime = today.GetTime(pid).AddMinutes(offset + iqMin);
                    if (iqTime <= now.AddSeconds(5))
                        iqTime = tomorrow.GetTime(pid).AddMinutes(offset + iqMin);
                    SetExact(ctx, BaseIqamah + idx, iqTime, "IQAMAH", pid);
                }
            }

            // جدولة وضع رمضان (السحور والإمساك قبل الفجر)
            CancelCode(ctx, ReqRamadanSuhoor);
            CancelCode(ctx, ReqRamadanImsak);
            int fajrOffset = AppPrefs.GetPrayerOffsetMinutes(ctx, PrayerId.Fajr);

            if (AppPrefs.IsRamadanSuhoorEnabled(ctx))
            {
                int sMin = AppPrefs.GetSuhoorMinutesBeforeFajr(ctx);
                DateTime sTime = today.Fajr.AddMinutes(fajrOffset - sMin);
                if (sTime <= now.AddSeconds(5))
                    sTime = tomorrow.Fajr.AddMinutes(fajrOffset - sMin);
                SetExact(ctx, ReqRamadanSuhoor, sTime, "RAMADAN_SUHOOR", PrayerId.Fajr);
            }

            if (AppPrefs.IsRamadanImsakEnabled(ctx))
            {
                int iMin = AppPrefs.GetImsakMinutesBeforeFajr(ctx);
                DateTime iTime = today.Fajr.AddMinutes(fajrOffset - iMin);
                if (iTime <= now.AddSeconds(5))
                    iTime = tomorrow.Fajr.AddMinutes(fajrOffset - iMin);
                SetExact(ctx, ReqRamadanImsak, iTime, "RAMADAN_IMSAK", PrayerId.Fajr);
            }

            // جدولة المنبهات اليدوية الإضافية المتعددة
            for (int k = 0; k < 20; k++) CancelCode(ctx, BaseExtraAlarms + k);
            var extras = AppPrefs.GetExtraAlarms(ctx);
            for (int i = 0; i < Math.Min(extras.Count, 20); i++)
            {
                var item = extras[i];
                if (!item.Enabled) continue;
                DateTime nextEx = FindNextMatchingWeekday(now, item.Hour, item.Minute, item.DaysMask);
                SetExact(ctx, BaseExtraAlarms + i, nextEx, item.IsIronMode ? "EXTRA_IRON" : "EXTRA_NORMAL", PrayerId.Manual, item.Label);
            }

            NotificationHelper.UpdatePersistentNotification(ctx);
            FajrWidgetProvider.RefreshAllWidgets(ctx);
        }

        public static DateTime FindNextMatchingWeekday(DateTime now, int hour, int minute, int daysMask)
        {
            if (daysMask <= 0) daysMask = 127;
            for (int addDays = 0; addDays <= 7; addDays++)
            {
                DateTime candidate = new DateTime(now.Year, now.Month, now.Day, hour, minute, 0).AddDays(addDays);
                if (candidate <= now.AddSeconds(5)) continue;
                int bit = 1 << (int)candidate.DayOfWeek;
                if ((daysMask & bit) != 0)
                    return candidate;
            }
            DateTime fallback = new DateTime(now.Year, now.Month, now.Day, hour, minute, 0);
            return fallback <= now.AddSeconds(5) ? fallback.AddDays(1) : fallback;
        }

        public static void ScheduleWakeupCheck(Context ctx, PrayerId pid, int minutes = 5)
        {
            SetExact(ctx, ReqWakeupCheck, DateTime.Now.AddMinutes(minutes), "WAKEUP_CHECK", pid);
        }

        public static void CancelWakeupCheck(Context ctx) => CancelCode(ctx, ReqWakeupCheck);

        public static void ScheduleMosqueSilentRestore(Context ctx, int durationMin)
        {
            SetExact(ctx, ReqMosqueSilentEnd, DateTime.Now.AddMinutes(durationMin), "MOSQUE_SILENT_END", PrayerId.Fajr);
        }

        private static void SetExact(Context ctx, int reqCode, DateTime triggerTime, string eventKind, PrayerId pid, string customTitle = "")
        {
            var am = (AlarmManager)ctx.GetSystemService(Context.AlarmService)!;
            var intent = new Intent(ctx, typeof(AlarmReceiver));
            intent.SetAction("com.yasser.fajrironalarm.TRIGGER_EVENT");
            intent.PutExtra("EVENT_KIND", eventKind);
            intent.PutExtra("PRAYER_ID", (int)pid);
            if (!string.IsNullOrEmpty(customTitle))
                intent.PutExtra("CUSTOM_TITLE", customTitle);

            var flags = PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable;
            var pi = PendingIntent.GetBroadcast(ctx, reqCode, intent, flags)!;

            long ms = new DateTimeOffset(triggerTime).ToUnixTimeMilliseconds();
            var showIntent = new Intent(ctx, typeof(MainActivity));
            var showPi = PendingIntent.GetActivity(ctx, reqCode, showIntent, flags);

            am.SetAlarmClock(new AlarmManager.AlarmClockInfo(ms, showPi), pi);
        }

        public static void CancelCode(Context ctx, int reqCode)
        {
            var am = (AlarmManager)ctx.GetSystemService(Context.AlarmService)!;
            var intent = new Intent(ctx, typeof(AlarmReceiver));
            intent.SetAction("com.yasser.fajrironalarm.TRIGGER_EVENT");
            var flags = PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable;
            var pi = PendingIntent.GetBroadcast(ctx, reqCode, intent, flags);
            if (pi != null) am.Cancel(pi);
        }
    }
}
