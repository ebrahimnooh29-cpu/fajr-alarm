using System;
using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using FajrIronAlarm.Models;
using FajrIronAlarm.Utils;

namespace FajrIronAlarm.Widgets
{
    [BroadcastReceiver(
        Name = "com.yasser.fajrironalarm.FajrWidgetProvider",
        Label = "منبه الفجر — الصلاة القادمة",
        Exported = true)]
    [IntentFilter(new[] { AppWidgetManager.ActionAppwidgetUpdate })]
    [MetaData("android.appwidget.provider", Resource = "@xml/fajr_widget_info")]
    public class FajrWidgetProvider : AppWidgetProvider
    {
        public override void OnUpdate(Context? context, AppWidgetManager? appWidgetManager, int[]? appWidgetIds)
        {
            if (context == null || appWidgetManager == null || appWidgetIds == null) return;
            foreach (int id in appWidgetIds)
            {
                UpdateSingleWidget(context, appWidgetManager, id);
            }
        }

        public static void RefreshAllWidgets(Context ctx)
        {
            try
            {
                var mgr = AppWidgetManager.GetInstance(ctx);
                if (mgr == null) return;
                var comp = new ComponentName(ctx, Java.Lang.Class.FromType(typeof(FajrWidgetProvider)));
                int[]? ids = mgr.GetAppWidgetIds(comp);
                if (ids != null && ids.Length > 0)
                {
                    foreach (int id in ids)
                        UpdateSingleWidget(ctx, mgr, id);
                }
            }
            catch { }
        }

        private static void UpdateSingleWidget(Context ctx, AppWidgetManager mgr, int widgetId)
        {
            DateTime now = DateTime.Now;
            double lat = AppPrefs.GetLatitude(ctx);
            double lng = AppPrefs.GetLongitude(ctx);
            double tz = TimeZoneInfo.Local.GetUtcOffset(now).TotalHours;
            var method = AppPrefs.GetCalcMethod(ctx);
            int asr = AppPrefs.GetAsrSchool(ctx);

            var today = PrayerTimesCalculator.Calculate(now, lat, lng, tz, method, asr);
            var (nextId, nextTime) = NotificationHelper.FindNextPrayer(ctx, today, now, lat, lng, tz, method, asr);

            DateTime fajrEff = today.Fajr.AddMinutes(AppPrefs.GetPrayerOffsetMinutes(ctx, PrayerId.Fajr));
            string hijri = HijriDateHelper.GetFormattedHijriDate(now, AppPrefs.GetHijriOffset(ctx));
            int streak = AppPrefs.GetFajrStreak(ctx);

            var views = new RemoteViews(ctx.PackageName, Android.Resource.Layout.SimpleListItem2);
            views.SetTextViewText(Android.Resource.Id.Text1, $"🕌 {PrayerMeta.GetArabicName(nextId)}: {nextTime:hh:mm tt}  |  الفجر: {fajrEff:hh:mm tt}");
            views.SetTextViewText(Android.Resource.Id.Text2, $"📅 {hijri}  •  🔥 الالتزام: {streak} يوم");
            views.SetTextColor(Android.Resource.Id.Text1, Color.ParseColor("#FBBF24"));
            views.SetTextColor(Android.Resource.Id.Text2, Color.White);
            views.SetInt(Android.Resource.Id.Text1, "setBackgroundColor", Color.ParseColor("#0B2933"));
            views.SetInt(Android.Resource.Id.Text2, "setBackgroundColor", Color.ParseColor("#071820"));

            var openIntent = new Intent(ctx, typeof(MainActivity));
            var pi = PendingIntent.GetActivity(ctx, widgetId, openIntent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
            views.SetOnClickPendingIntent(Android.Resource.Id.Text1, pi);
            views.SetOnClickPendingIntent(Android.Resource.Id.Text2, pi);

            mgr.UpdateAppWidget(widgetId, views);
        }
    }
}
