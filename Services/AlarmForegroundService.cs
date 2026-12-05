using System;
using System.Threading;
using Android.App;
using Android.Content;
using Android.Media;
using Android.OS;
using FajrIronAlarm.Models;
using FajrIronAlarm.Utils;

namespace FajrIronAlarm
{
    [Service(
        Name = "com.yasser.fajrironalarm.AlarmForegroundService",
        Enabled = true,
        Exported = false,
        ForegroundServiceType = Android.Content.PM.ForegroundService.TypeMediaPlayback)]
    public class AlarmForegroundService : Service
    {
        public const string ActionStopNormal = "com.yasser.fajrironalarm.STOP_NORMAL";
        private const int NotificationId = 9999;

        private MediaPlayer? _mediaPlayer;
        private Vibrator? _vibrator;
        private PowerManager.WakeLock? _wakeLock;
        private Timer? _volumeEnforcerTimer;
        private Timer? _escalationTimer;
        private AudioManager? _audioManager;

        private PrayerId _prayerId = PrayerId.Fajr;
        private bool _isIronMode = true;
        private bool _isWakeupCheck = false;
        private bool _isEscalated = false;

        public override IBinder? OnBind(Intent? intent) => null;

        public override void OnCreate()
        {
            base.OnCreate();
            NotificationHelper.EnsureChannels(this);
            _audioManager = (AudioManager?)GetSystemService(AudioService);

            var pm = (PowerManager?)GetSystemService(PowerService);
            _wakeLock = pm?.NewWakeLock(WakeLockFlags.Partial, "FajrIronAlarm::AlarmWakeLock");
            _wakeLock?.Acquire();
        }

        public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
        {
            if (intent?.Action == ActionStopNormal && !_isIronMode)
            {
                AppPrefs.SetAlarmCurrentlyRinging(this, false);
                StopSelf();
                return StartCommandResult.NotSticky;
            }

            _prayerId = (PrayerId)(intent?.GetIntExtra("PRAYER_ID", 0) ?? 0);
            _isIronMode = intent?.GetBooleanExtra("IS_IRON", true) ?? true;
            _isWakeupCheck = intent?.GetBooleanExtra("IS_WAKEUP_CHECK", false) ?? false;
            _isEscalated = false;

            var ringIntent = new Intent(this, typeof(AlarmRingActivity));
            ringIntent.PutExtra("PRAYER_ID", (int)_prayerId);
            ringIntent.PutExtra("IS_IRON", _isIronMode);
            ringIntent.PutExtra("IS_WAKEUP_CHECK", _isWakeupCheck);
            ringIntent.AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.NoUserAction);

            var pFlags = PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable;
            var fullPending = PendingIntent.GetActivity(this, 0, ringIntent, pFlags);

            string channel = _isIronMode ? NotificationHelper.ChannelIronAlarm : NotificationHelper.ChannelNormalAdhan;
            string prayerName = PrayerMeta.GetArabicName(_prayerId);

            var builder = new Notification.Builder(this, channel)
                .SetContentTitle(_isWakeupCheck ? "⚠️ فحص الاستيقاظ!" : $"🕌 حان موعد {prayerName}")!
                .SetContentText(_isIronMode ? "اضغط لإتمام التحدي وإيقاف المنبه الحديدي" : "اضغط لإيقاف الأذان")!
                .SetSmallIcon(Resource.Drawable.ic_notif_icon)!
                .SetCategory(Notification.CategoryAlarm)!
                .SetOngoing(true)!
                .SetAutoCancel(false)!
                .SetFullScreenIntent(fullPending, true)!
                .SetContentIntent(fullPending)!;

            if (!_isIronMode)
            {
                var stopIntent = new Intent(this, typeof(AlarmForegroundService));
                stopIntent.SetAction(ActionStopNormal);
                var stopPending = PendingIntent.GetService(this, 77, stopIntent, pFlags);
#pragma warning disable CS0618
                builder.AddAction(0, "🛑 إيقاف الأذان", stopPending);
#pragma warning restore CS0618
            }

            if (Build.VERSION.SdkInt >= BuildVersionCodes.Q)
                StartForeground(NotificationId, builder.Build(), Android.Content.PM.ForegroundService.TypeMediaPlayback);
            else
                StartForeground(NotificationId, builder.Build());

            StartActivity(ringIntent);
            StartAudioAndVibration();

            _volumeEnforcerTimer?.Dispose();
            if (_isIronMode)
            {
                _volumeEnforcerTimer = new Timer(_ => EnforceAlarmVolume(), null, 0, 300);
            }

            _escalationTimer?.Dispose();
            if (_isIronMode && AppPrefs.IsAudioEscalationEnabled(this))
            {
                int sec = AppPrefs.GetEscalationSeconds(this);
                _escalationTimer = new Timer(_ => TriggerEscalation(), null, sec * 1000, Timeout.Infinite);
            }

            return _isIronMode ? StartCommandResult.Sticky : StartCommandResult.NotSticky;
        }

        private void EnforceAlarmVolume()
        {
            if (_audioManager == null) return;
            try
            {
                int maxVol = _audioManager.GetStreamMaxVolume(Android.Media.Stream.Alarm);
                int pct = _isEscalated ? 100 : AppPrefs.GetForcedVolumePercent(this);
                int target = Math.Max(1, (int)Math.Round(maxVol * (pct / 100.0)));

                if (_audioManager.GetStreamVolume(Android.Media.Stream.Alarm) < target)
                    _audioManager.SetStreamVolume(Android.Media.Stream.Alarm, target, 0);

                if (Build.VERSION.SdkInt >= BuildVersionCodes.M && _audioManager.IsStreamMute(Android.Media.Stream.Alarm))
                    _audioManager.AdjustStreamVolume(Android.Media.Stream.Alarm, Adjust.Unmute, 0);
            }
            catch { }
        }

        private void TriggerEscalation()
        {
            if (_isEscalated) return;
            _isEscalated = true;
            try
            {
                EnforceAlarmVolume();
                PlayResolvedAudio(forceBrutalBell: true);
            }
            catch { }
        }

        private void StartAudioAndVibration()
        {
            if (_isIronMode) EnforceAlarmVolume();
            PlayResolvedAudio(forceBrutalBell: false);

            try
            {
                _vibrator = (Vibrator?)GetSystemService(VibratorService);
                long[] pattern = _isIronMode
                    ? new long[] { 0, 900, 250, 900, 250, 1300 }
                    : new long[] { 0, 500, 1000 };

                if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
                {
                    var attrs = new AudioAttributes.Builder()
                        .SetUsage(AudioUsageKind.Alarm)!
                        .SetContentType(AudioContentType.Sonification)!
                        .Build()!;
                    _vibrator?.Vibrate(VibrationEffect.CreateWaveform(pattern, _isIronMode ? 0 : -1), attrs);
                }
                else
                {
#pragma warning disable CS0618
                    _vibrator?.Vibrate(pattern, _isIronMode ? 0 : -1);
#pragma warning restore CS0618
                }
            }
            catch { }
        }

        private void PlayResolvedAudio(bool forceBrutalBell)
        {
            try
            {
                _mediaPlayer?.Stop();
                _mediaPlayer?.Release();
                _mediaPlayer = new MediaPlayer();

                var attrs = new AudioAttributes.Builder()
                    .SetUsage(AudioUsageKind.Alarm)!
                    .SetContentType(AudioContentType.Music)!
                    .Build()!;
                _mediaPlayer.SetAudioAttributes(attrs);

                if (forceBrutalBell)
                {
                    _mediaPlayer.SetDataSource(SoundGenerator.EnsureBuiltInAlarmFile(this, 0));
                }
                else
                {
                    int pSound = AppPrefs.GetPrayerSoundType(this, _prayerId);
                    string pUri = AppPrefs.GetPrayerCustomAudioUri(this, _prayerId);

                    int resolvedType;
                    string resolvedUri;

                    if (pSound >= 0)
                    {
                        resolvedType = pSound;
                        resolvedUri = pUri;
                    }
                    else if (_prayerId == PrayerId.Fajr || _prayerId == PrayerId.Manual || _prayerId == PrayerId.LastThird)
                    {
                        resolvedType = AppPrefs.GetDefaultFajrSoundType(this);
                        resolvedUri = AppPrefs.GetDefaultFajrAudioUri(this);
                    }
                    else
                    {
                        resolvedType = AppPrefs.GetDefaultOtherSoundType(this);
                        resolvedUri = AppPrefs.GetDefaultOtherAudioUri(this);
                    }

                    if (resolvedType == 3 && !string.IsNullOrEmpty(resolvedUri))
                    {
                        try
                        {
                            _mediaPlayer.SetDataSource(this, Android.Net.Uri.Parse(resolvedUri)!);
                        }
                        catch
                        {
                            _mediaPlayer.SetDataSource(SoundGenerator.EnsureBuiltInAlarmFile(this, 0));
                        }
                    }
                    else
                    {
                        int builtIn = (resolvedType >= 0 && resolvedType <= 2) ? resolvedType : 0;
                        _mediaPlayer.SetDataSource(SoundGenerator.EnsureBuiltInAlarmFile(this, builtIn));
                    }
                }

                _mediaPlayer.Looping = _isIronMode;
                if (!_isIronMode)
                {
                    _mediaPlayer.Completion += (s, e) =>
                    {
                        AppPrefs.SetAlarmCurrentlyRinging(this, false);
                        StopSelf();
                    };
                }

                _mediaPlayer.Prepare();
                _mediaPlayer.Start();
            }
            catch
            {
                try
                {
                    _mediaPlayer = new MediaPlayer();
                    _mediaPlayer.SetAudioAttributes(new AudioAttributes.Builder().SetUsage(AudioUsageKind.Alarm)!.Build()!);
                    _mediaPlayer.SetDataSource(SoundGenerator.EnsureBuiltInAlarmFile(this, 0));
                    _mediaPlayer.Looping = _isIronMode;
                    _mediaPlayer.Prepare();
                    _mediaPlayer.Start();
                }
                catch { }
            }
        }

        public override void OnTaskRemoved(Intent? rootIntent)
        {
            base.OnTaskRemoved(rootIntent);
            if (_isIronMode && AppPrefs.IsAntiKillEnabled(this) && AppPrefs.IsAlarmCurrentlyRinging(this))
            {
                var restart = new Intent(ApplicationContext, typeof(AlarmReceiver));
                restart.SetAction("com.yasser.fajrironalarm.TRIGGER_EVENT");
                restart.PutExtra("EVENT_KIND", _isWakeupCheck ? "WAKEUP_CHECK" : "MAIN_PRAYER");
                restart.PutExtra("PRAYER_ID", (int)_prayerId);
                SendBroadcast(restart);
            }
        }

        public override void OnDestroy()
        {
            _volumeEnforcerTimer?.Dispose();
            _escalationTimer?.Dispose();
            try { _mediaPlayer?.Stop(); _mediaPlayer?.Release(); _mediaPlayer = null; } catch { }
            try { _vibrator?.Cancel(); } catch { }
            try { if (_wakeLock != null && _wakeLock.IsHeld) _wakeLock.Release(); } catch { }
            base.OnDestroy();
        }
    }
}
