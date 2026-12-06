using System;
using System.Threading;
using Android.App;
using Android.Content;
using Android.Hardware.Camera2;
using Android.Media;
using Android.Media.Audiofx;
using Android.OS;
using FajrIronAlarm.Models;
using FajrIronAlarm.Utils;

namespace FajrIronAlarm
{
    [Service(
        Name = "com.yasser.fajrironalarm.AlarmForegroundService",
        Enabled = true,
        Exported = false,
        DirectBootAware = true,
        ForegroundServiceType = Android.Content.PM.ForegroundService.TypeMediaPlayback)]
    public class AlarmForegroundService : Service
    {
        public const string ActionStopNormal = "com.yasser.fajrironalarm.STOP_NORMAL";
        public const string ActionPauseFlash = "com.yasser.fajrironalarm.PAUSE_FLASH";
        public const string ActionResumeFlash = "com.yasser.fajrironalarm.RESUME_FLASH";
        private const int NotificationId = 9999;

        private MediaPlayer? _mediaPlayer;
        private LoudnessEnhancer? _loudnessEnhancer;
        private Vibrator? _vibrator;
        private PowerManager.WakeLock? _wakeLock;
        private Timer? _volumeEnforcerTimer;
        private Timer? _escalationTimer;
        private Timer? _flashTimer;
        private AudioManager? _audioManager;
        private CameraManager? _cameraManager;
        private string? _flashCameraId;
        private bool _flashState = false;
        private bool _flashPaused = false;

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
            _cameraManager = (CameraManager?)GetSystemService(CameraService);
            _flashCameraId = FindFlashCameraId();

            var pm = (PowerManager?)GetSystemService(PowerService);
            _wakeLock = pm?.NewWakeLock(WakeLockFlags.Partial, "FajrIronAlarm::AlarmWakeLock");
            _wakeLock?.Acquire();
        }

        public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
        {
            string? act = intent?.Action;
            if (act == ActionStopNormal && !_isIronMode)
            {
                AppPrefs.SetAlarmCurrentlyRinging(this, false);
                StopSelf();
                return StartCommandResult.NotSticky;
            }
            if (act == ActionPauseFlash)
            {
                _flashPaused = true;
                SetTorchSafe(false);
                return StartCommandResult.Sticky;
            }
            if (act == ActionResumeFlash)
            {
                _flashPaused = false;
                return StartCommandResult.Sticky;
            }

            _prayerId = (PrayerId)(intent?.GetIntExtra("PRAYER_ID", 0) ?? 0);
            _isIronMode = intent?.GetBooleanExtra("IS_IRON", true) ?? true;
            _isWakeupCheck = intent?.GetBooleanExtra("IS_WAKEUP_CHECK", false) ?? false;
            string overrideTitle = intent?.GetStringExtra("OVERRIDE_TITLE") ?? "";
            _isEscalated = false;

            var ringIntent = new Intent(this, typeof(AlarmRingActivity));
            ringIntent.PutExtra("PRAYER_ID", (int)_prayerId);
            ringIntent.PutExtra("IS_IRON", _isIronMode);
            ringIntent.PutExtra("IS_WAKEUP_CHECK", _isWakeupCheck);
            if (!string.IsNullOrEmpty(overrideTitle))
                ringIntent.PutExtra("OVERRIDE_TITLE", overrideTitle);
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
                builder.AddAction(0, "🛑 إيقاف الأذان", stopPending);
            }

            if (Build.VERSION.SdkInt >= BuildVersionCodes.Q)
                StartForeground(NotificationId, builder.Build(), Android.Content.PM.ForegroundService.TypeMediaPlayback);
            else
                StartForeground(NotificationId, builder.Build());

            StartActivity(ringIntent);
            StartAudioAndVibration();

            // مؤقت فرض الصوت كل 250ms
            _volumeEnforcerTimer?.Dispose();
            if (_isIronMode)
            {
                _volumeEnforcerTimer = new Timer(_ => EnforceAlarmVolume(), null, 0, 250);
            }

            // مؤقت فلاش الكاميرا المتقطع (Strobe Light)
            _flashTimer?.Dispose();
            if (_isIronMode && AppPrefs.IsFlashStrobeEnabled(this) && _flashCameraId != null)
            {
                _flashTimer = new Timer(_ => ToggleFlashTick(), null, 0, 350);
            }

            // مؤقت التصعيد الذكي للصوت
            _escalationTimer?.Dispose();
            if (_isIronMode && AppPrefs.IsAudioEscalationEnabled(this))
            {
                int sec = AppPrefs.GetEscalationSeconds(this);
                _escalationTimer = new Timer(_ => TriggerEscalation(), null, sec * 1000, Timeout.Infinite);
            }

            return _isIronMode ? StartCommandResult.Sticky : StartCommandResult.NotSticky;
        }

        private string? FindFlashCameraId()
        {
            try
            {
                if (_cameraManager == null) return null;
                foreach (var id in _cameraManager.GetCameraIdList())
                {
                    var chars = _cameraManager.GetCameraCharacteristics(id);
                    var hasFlash = (Java.Lang.Boolean?)chars.Get(CameraCharacteristics.FlashInfoAvailable);
                    var facing = (Java.Lang.Integer?)chars.Get(CameraCharacteristics.LensFacing);
                    if (hasFlash != null && hasFlash.BooleanValue() &&
                        facing != null && facing.IntValue() == (int)LensFacing.Back)
                    {
                        return id;
                    }
                }
            }
            catch { }
            return null;
        }

        private void ToggleFlashTick()
        {
            if (_flashPaused || _flashCameraId == null) return;
            _flashState = !_flashState;
            SetTorchSafe(_flashState);
        }

        private void SetTorchSafe(bool enabled)
        {
            try
            {
                if (_cameraManager != null && _flashCameraId != null)
                    _cameraManager.SetTorchMode(_flashCameraId, enabled);
            }
            catch { }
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
                PlayResolvedAudio(forceIronSiren: true);
            }
            catch { }
        }

        private void StartAudioAndVibration()
        {
            if (_isIronMode) EnforceAlarmVolume();
            PlayResolvedAudio(forceIronSiren: false);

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
                    _vibrator?.Vibrate(pattern, _isIronMode ? 0 : -1);
                }
            }
            catch { }
        }

        private void ReleaseAudioObjects()
        {
            try { _loudnessEnhancer?.Release(); _loudnessEnhancer = null; } catch { }
            try { _mediaPlayer?.Stop(); _mediaPlayer?.Release(); _mediaPlayer = null; } catch { }
        }

        private void AttachLoudnessBooster()
        {
            if (_mediaPlayer == null) return;
            if (!AppPrefs.IsLoudnessBoosterEnabled(this) && !_isEscalated) return;
            try
            {
                _loudnessEnhancer = new LoudnessEnhancer(_mediaPlayer.AudioSessionId);
                // +1000 millibels = +10 dB تضخيم رقمي إضافي فوق مستوى النظام
                _loudnessEnhancer.SetTargetGain(_isEscalated ? 1200 : 950);
                _loudnessEnhancer.SetEnabled(true);
            }
            catch { }
        }

        private void PlayResolvedAudio(bool forceIronSiren)
        {
            try
            {
                ReleaseAudioObjects();
                _mediaPlayer = new MediaPlayer();

                var attrs = new AudioAttributes.Builder()
                    .SetUsage(AudioUsageKind.Alarm)!
                    .SetContentType(AudioContentType.Music)!
                    .Build()!;
                _mediaPlayer.SetAudioAttributes(attrs);

                if (forceIronSiren)
                {
                    var sirenUri = SoundGenerator.TryGetBundledRawUri(this, SoundCatalog.IronSirenIndex);
                    if (sirenUri != null)
                        _mediaPlayer.SetDataSource(this, sirenUri);
                    else
                        _mediaPlayer.SetDataSource(SoundGenerator.EnsureEmergencyBrutalBell(this));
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

                    bool sourceLoaded = false;
                    if (resolvedType == SoundCatalog.CustomFileIndex && !string.IsNullOrEmpty(resolvedUri))
                    {
                        try
                        {
                            _mediaPlayer.SetDataSource(this, Android.Net.Uri.Parse(resolvedUri)!);
                            sourceLoaded = true;
                        }
                        catch { }
                    }
                    else if (resolvedType >= 0 && resolvedType < SoundCatalog.BuiltInResourceNames.Length)
                    {
                        var bundledUri = SoundGenerator.TryGetBundledRawUri(this, resolvedType);
                        if (bundledUri != null)
                        {
                            _mediaPlayer.SetDataSource(this, bundledUri);
                            sourceLoaded = true;
                        }
                    }

                    if (!sourceLoaded)
                    {
                        _mediaPlayer.SetDataSource(SoundGenerator.EnsureEmergencyBrutalBell(this));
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
                AttachLoudnessBooster();
                _mediaPlayer.Start();
            }
            catch
            {
                try
                {
                    ReleaseAudioObjects();
                    _mediaPlayer = new MediaPlayer();
                    _mediaPlayer.SetAudioAttributes(new AudioAttributes.Builder().SetUsage(AudioUsageKind.Alarm)!.Build()!);
                    _mediaPlayer.SetDataSource(SoundGenerator.EnsureEmergencyBrutalBell(this));
                    _mediaPlayer.Looping = _isIronMode;
                    _mediaPlayer.Prepare();
                    AttachLoudnessBooster();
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
            _flashTimer?.Dispose();
            SetTorchSafe(false);
            ReleaseAudioObjects();
            try { _vibrator?.Cancel(); } catch { }
            try { if (_wakeLock != null && _wakeLock.IsHeld) _wakeLock.Release(); } catch { }
            base.OnDestroy();
        }
    }
}
