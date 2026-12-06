using Android.App;
using Android.Content;
using Android.OS;
using FajrIronAlarm.Models;
using FajrIronAlarm.Utils;

namespace FajrIronAlarm
{
    [BroadcastReceiver(
        Name = "com.yasser.fajrironalarm.AlarmReceiver",
        Enabled = true,
        Exported = true,
        DirectBootAware = true)]
    [IntentFilter(new[] {
        Intent.ActionBootCompleted,
        Intent.ActionLockedBootCompleted,
        Intent.ActionTimezoneChanged,
        Intent.ActionTimeChanged,
        "com.yasser.fajrironalarm.TRIGGER_EVENT"
    })]
    public class AlarmReceiver : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent)
        {
            if (context == null || intent == null) return;

            string action = intent.Action ?? "";

            if (action == Intent.ActionBootCompleted ||
                action == Intent.ActionLockedBootCompleted ||
                action == Intent.ActionTimezoneChanged ||
                action == Intent.ActionTimeChanged)
            {
                AlarmScheduler.ScheduleAll(context);
                if (AppPrefs.IsAlarmCurrentlyRinging(context))
                {
                    var activePid = (PrayerId)AppPrefs.GetActiveRingingPrayerId(context);
                    bool iron = AppPrefs.IsActiveRingingIronMode(context);
                    StartAlarmService(context, activePid, iron, isWakeupCheck: false);
                }
                return;
            }

            string eventKind = intent.GetStringExtra("EVENT_KIND") ?? "MAIN_PRAYER";
            var pid = (PrayerId)intent.GetIntExtra("PRAYER_ID", 0);
            string customTitle = intent.GetStringExtra("CUSTOM_TITLE") ?? "";

            if (eventKind == "MAIN_PRAYER" || eventKind == "PRE_ADHAN" || eventKind == "IQAMAH" ||
                eventKind == "RAMADAN_SUHOOR" || eventKind == "RAMADAN_IMSAK" ||
                eventKind == "EXTRA_IRON" || eventKind == "EXTRA_NORMAL")
            {
                AlarmScheduler.ScheduleAll(context);
            }

            if (eventKind == "RAMADAN_SUHOOR")
            {
                StartAlarmService(context, PrayerId.Fajr, isIronMode: true, isWakeupCheck: false, overrideTitle: "🌙 وقت السحور المبارك! تسحّروا فإن في السحور بركة");
                return;
            }

            if (eventKind == "RAMADAN_IMSAK")
            {
                NotificationHelper.ShowSimpleNotification(
                    context,
                    NotificationHelper.NotifIdInfoBase + 60,
                    "⏳ تنبيه الإمساك قبل أذان الفجر",
                    $"تبقّى {AppPrefs.GetImsakMinutesBeforeFajr(context)} دقيقة على أذان الفجر."
                );
                return;
            }

            if (eventKind == "EXTRA_IRON" || eventKind == "EXTRA_NORMAL")
            {
                StartAlarmService(
                    context,
                    PrayerId.Manual,
                    isIronMode: eventKind == "EXTRA_IRON",
                    isWakeupCheck: false,
                    overrideTitle: string.IsNullOrEmpty(customTitle) ? "⏰ منبه إضافي" : $"⏰ {customTitle}"
                );
                return;
            }

            if (eventKind == "PRE_ADHAN")
            {
                int min = AppPrefs.GetPreAdhanMinutes(context, pid);
                NotificationHelper.ShowSimpleNotification(
                    context,
                    NotificationHelper.NotifIdInfoBase + (int)pid,
                    $"⏳ اقترب موعد {PrayerMeta.GetArabicName(pid)}",
                    $"تبقّى {min} دقيقة على دخول الوقت — استعد للوضوء والصلاة."
                );
                return;
            }

            if (eventKind == "IQAMAH")
            {
                if (AppPrefs.IsIqamahEnabled(context, pid))
                {
                    NotificationHelper.ShowSimpleNotification(
                        context,
                        NotificationHelper.NotifIdInfoBase + 20 + (int)pid,
                        $"🕌 حان وقت إقامة {PrayerMeta.GetArabicName(pid)}",
                        "أقم الصلاة — بارك الله فيك."
                    );
                }

                if (AppPrefs.IsMosqueAutoSilentEnabled(context) && !AppPrefs.IsAlarmCurrentlyRinging(context))
                {
                    TrySetMosqueSilent(context, enable: true);
                    int dur = AppPrefs.GetMosqueSilentDurationMin(context);
                    AlarmScheduler.ScheduleMosqueSilentRestore(context, dur);
                }
                return;
            }

            if (eventKind == "MOSQUE_SILENT_END")
            {
                TrySetMosqueSilent(context, enable: false);
                return;
            }

            if (eventKind == "WAKEUP_CHECK")
            {
                StartAlarmService(context, pid, isIronMode: true, isWakeupCheck: true);
                return;
            }

            var mode = AppPrefs.GetPrayerAlertMode(context, pid);
            if (mode == AlertMode.Disabled) return;

            if (mode == AlertMode.SilentNotification)
            {
                NotificationHelper.ShowSimpleNotification(
                    context,
                    NotificationHelper.NotifIdInfoBase + 40 + (int)pid,
                    $"🕌 حان الآن موعد {PrayerMeta.GetArabicName(pid)}",
                    "تقبل الله طاعتكم."
                );
                return;
            }

            bool isIron = (mode == AlertMode.IronAlarm);
            StartAlarmService(context, pid, isIronMode: isIron, isWakeupCheck: false);
        }

        public static void StartAlarmService(Context context, PrayerId pid, bool isIronMode, bool isWakeupCheck, string overrideTitle = "")
        {
            AppPrefs.SetAlarmCurrentlyRinging(context, true);
            AppPrefs.SetActiveRingingPrayerId(context, (int)pid);
            AppPrefs.SetActiveRingingIronMode(context, isIronMode);

            var svc = new Intent(context, typeof(AlarmForegroundService));
            svc.PutExtra("PRAYER_ID", (int)pid);
            svc.PutExtra("IS_IRON", isIronMode);
            svc.PutExtra("IS_WAKEUP_CHECK", isWakeupCheck);
            if (!string.IsNullOrEmpty(overrideTitle))
                svc.PutExtra("OVERRIDE_TITLE", overrideTitle);

            if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
                context.StartForegroundService(svc);
            else
                context.StartService(svc);
        }

        private static void TrySetMosqueSilent(Context ctx, bool enable)
        {
            if (Build.VERSION.SdkInt < BuildVersionCodes.M) return;
            try
            {
                var nm = (NotificationManager?)ctx.GetSystemService(Context.NotificationService);
                if (nm != null && nm.IsNotificationPolicyAccessGranted)
                {
                    nm.SetInterruptionFilter(enable ? InterruptionFilter.Alarms : InterruptionFilter.All);
                }
            }
            catch { }
        }
    }
}
