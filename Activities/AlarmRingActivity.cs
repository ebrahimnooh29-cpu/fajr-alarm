using System;
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Hardware;
using Android.OS;
using Android.Text;
using Android.Views;
using Android.Widget;
using FajrIronAlarm.Models;
using FajrIronAlarm.Utils;

namespace FajrIronAlarm
{
    [Activity(
        Name = "com.yasser.fajrironalarm.AlarmRingActivity",
        Label = "تنبيه الصلاة",
        Exported = true,
        ExcludeFromRecents = true,
        LaunchMode = Android.Content.PM.LaunchMode.SingleInstance,
        ScreenOrientation = Android.Content.PM.ScreenOrientation.Portrait,
        Theme = "@style/AlarmTheme")]
    public class AlarmRingActivity : Activity, ISensorEventListener
    {
        private const int ReqVerifyQr = 3001;

        private PrayerId _prayerId = PrayerId.Fajr;
        private bool _isIronMode = true;
        private bool _isWakeupCheck = false;

        private SensorManager? _sensorManager;
        private Sensor? _accelerometer;

        private bool _needMath;
        private bool _needShake;
        private bool _needQr;

        private int _mathRemaining;
        private int _currentExpectedAnswer;

        private int _shakeCount;
        private int _shakeTarget;
        private long _lastShakeTime;

        private bool _qrVerified;

        private TextView _txtStatus = null!;
        private TextView? _txtMathQuestion;
        private EditText? _edtMathAnswer;
        private Button? _btnSubmitMath;
        private TextView? _txtShakeProgress;
        private Button? _btnScanQr;
        private Button _btnDismiss = null!;

        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);

            if (Build.VERSION.SdkInt >= BuildVersionCodes.OMr1)
            {
                SetShowWhenLocked(true);
                SetTurnScreenOn(true);
                var km = (KeyguardManager?)GetSystemService(KeyguardService);
                km?.RequestDismissKeyguard(this, null);
            }
#pragma warning disable CS0618
            Window?.AddFlags(WindowManagerFlags.KeepScreenOn |
                             WindowManagerFlags.DismissKeyguard |
                             WindowManagerFlags.ShowWhenLocked |
                             WindowManagerFlags.TurnScreenOn);
#pragma warning restore CS0618

            _prayerId = (PrayerId)(Intent?.GetIntExtra("PRAYER_ID", 0) ?? 0);
            _isIronMode = Intent?.GetBooleanExtra("IS_IRON", true) ?? true;
            _isWakeupCheck = Intent?.GetBooleanExtra("IS_WAKEUP_CHECK", false) ?? false;

            if (_isIronMode)
            {
                _needMath = AppPrefs.IsMathChallengeEnabled(this);
                _needShake = AppPrefs.IsShakeChallengeEnabled(this);
                _needQr = !_isWakeupCheck && AppPrefs.IsQrChallengeEnabled(this);

                _mathRemaining = _isWakeupCheck ? 1 : AppPrefs.GetMathCount(this);
                _shakeTarget = _isWakeupCheck ? 15 : AppPrefs.GetShakeTarget(this);
                _qrVerified = !_needQr;
            }
            else
            {
                _needMath = false;
                _needShake = false;
                _needQr = false;
                _qrVerified = true;
            }

            BuildRingUi();

            if (_needMath) GenerateNextMathProblem();
            if (_needShake) InitAccelerometer();

            UpdateChallengeState();
        }

        private void BuildRingUi()
        {
            var scroll = new ScrollView(this);
            scroll.SetBackgroundColor(Color.ParseColor(_isIronMode ? "#1A0505" : "#071E26"));

            var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
            root.SetPadding(36, 54, 36, 54);
            root.SetGravity(GravityFlags.CenterHorizontal);

            string titleText = _isWakeupCheck
                ? "⚠️ فحص الاستيقاظ! هل عدت للنوم؟"
                : (_prayerId == PrayerId.Fajr ? "🕌 الصلاة خيرٌ من النوم!" : $"🕌 حان موعد {PrayerMeta.GetArabicName(_prayerId)}");

            var header = new TextView(this)
            {
                Text = titleText,
                TextSize = 26,
                Gravity = GravityFlags.Center
            };
            header.SetTextColor(Color.ParseColor("#FBBF24"));
            header.SetTypeface(null, TypefaceStyle.Bold);
            root.AddView(header);

            var timeNow = new TextView(this)
            {
                Text = DateTime.Now.ToString("hh:mm tt"),
                TextSize = 44,
                Gravity = GravityFlags.Center
            };
            timeNow.SetTextColor(Color.White);
            timeNow.SetTypeface(null, TypefaceStyle.Bold);
            timeNow.SetPadding(0, 10, 0, 12);
            root.AddView(timeNow);

            _txtStatus = new TextView(this)
            {
                TextSize = 15,
                Gravity = GravityFlags.Center
            };
            _txtStatus.SetTextColor(Color.ParseColor(_isIronMode ? "#FCA5A5" : "#93C5FD"));
            _txtStatus.SetPadding(0, 0, 0, 24);
            root.AddView(_txtStatus);

            if (_needMath)
            {
                var mathCard = CreateChallengeBox("🧮 التحدي الأول: حل المسائل الحسابية");

                _txtMathQuestion = new TextView(this) { TextSize = 24, Gravity = GravityFlags.Center };
                _txtMathQuestion.SetTextColor(Color.ParseColor("#38BDF8"));
                _txtMathQuestion.SetTypeface(null, TypefaceStyle.Bold);
                mathCard.AddView(_txtMathQuestion);

                _edtMathAnswer = new EditText(this)
                {
                    Hint = "اكتب الناتج هنا...",
                    InputType = InputTypes.ClassNumber | InputTypes.NumberFlagSigned,
                    TextSize = 20,
                    Gravity = GravityFlags.Center
                };
                _edtMathAnswer.SetTextColor(Color.White);
                _edtMathAnswer.SetHintTextColor(Color.Gray);
                mathCard.AddView(_edtMathAnswer);

                _btnSubmitMath = new Button(this) { Text = "تحقق من الإجابة", TextSize = 16 };
                _btnSubmitMath.SetBackgroundColor(Color.ParseColor("#0284C7"));
                _btnSubmitMath.SetTextColor(Color.White);
                _btnSubmitMath.Click += (s, e) => CheckMathAnswer();
                mathCard.AddView(_btnSubmitMath);

                root.AddView(mathCard);
            }

            if (_needShake)
            {
                var shakeCard = CreateChallengeBox("📳 التحدي الثاني: هزّ الهاتف بقوة");
                _txtShakeProgress = new TextView(this) { TextSize = 20, Gravity = GravityFlags.Center };
                _txtShakeProgress.SetTextColor(Color.ParseColor("#34D399"));
                _txtShakeProgress.SetTypeface(null, TypefaceStyle.Bold);
                shakeCard.AddView(_txtShakeProgress);
                root.AddView(shakeCard);
            }

            if (_needQr)
            {
                var qrCard = CreateChallengeBox("📷 التحدي الثالث: امسح رمز QR");
                _btnScanQr = new Button(this) { Text = "فتح الكاميرا لمسح الرمز", TextSize = 16 };
                _btnScanQr.SetBackgroundColor(Color.ParseColor("#6366F1"));
                _btnScanQr.SetTextColor(Color.White);
                _btnScanQr.Click += (s, e) =>
                {
                    var intent = new Intent(this, typeof(QrScannerActivity));
                    intent.PutExtra("MODE", "VERIFY");
                    StartActivityForResult(intent, ReqVerifyQr);
                };
                qrCard.AddView(_btnScanQr);
                root.AddView(qrCard);
            }

            if (!_isIronMode)
            {
                var duaCard = CreateChallengeBox("🤲 دعاء ما بعد الأذان");
                var duaTxt = new TextView(this)
                {
                    Text = "«اللهم ربَّ هذه الدعوةِ التامّةِ، والصلاةِ القائمةِ، آتِ محمداً الوسيلةَ والفضيلةَ، وابعثه مقاماً محموداً الذي وعدتَه»",
                    TextSize = 16,
                    Gravity = GravityFlags.Center
                };
                duaTxt.SetTextColor(Color.ParseColor("#E2E8F0"));
                duaCard.AddView(duaTxt);
                root.AddView(duaCard);
            }

            _btnDismiss = new Button(this)
            {
                Text = _isIronMode ? "🔒 أكمل التحديات أعلاه لإيقاف المنبه" : "🛑 إيقاف الأذان",
                TextSize = 18,
                Enabled = !_isIronMode
            };
            _btnDismiss.SetBackgroundColor(Color.ParseColor(_isIronMode ? "#374151" : "#059669"));
            _btnDismiss.SetTextColor(Color.White);
            var lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 150);
            lp.SetMargins(0, 24, 0, 0);
            _btnDismiss.LayoutParameters = lp;
            _btnDismiss.Click += (s, e) => StopAlarmCompletely();
            root.AddView(_btnDismiss);

            scroll.AddView(root);
            SetContentView(scroll);
        }

        private void GenerateNextMathProblem()
        {
            var rnd = new Random();
            int a = rnd.Next(12, 49);
            int b = rnd.Next(11, 39);
            int c = rnd.Next(3, 9);
            _currentExpectedAnswer = (a + b) * c;
            if (_txtMathQuestion != null) _txtMathQuestion.Text = $"({a} + {b}) × {c} = ؟  (المتبقي: {_mathRemaining})";
            if (_edtMathAnswer != null) _edtMathAnswer.Text = "";
        }

        private void CheckMathAnswer()
        {
            if (int.TryParse(_edtMathAnswer?.Text?.Trim(), out int ans) && ans == _currentExpectedAnswer)
            {
                _mathRemaining--;
                if (_mathRemaining <= 0)
                {
                    _needMath = false;
                    if (_txtMathQuestion != null) _txtMathQuestion.Text = "✅ تم اجتياز التحدي الحسابي!";
                    if (_edtMathAnswer != null) _edtMathAnswer.Enabled = false;
                    if (_btnSubmitMath != null) _btnSubmitMath.Enabled = false;
                }
                else GenerateNextMathProblem();

                UpdateChallengeState();
            }
            else
            {
                Toast.MakeText(this, "إجابة خاطئة! ركّز وحاول مجدداً", ToastLength.Short)!.Show();
                if (_edtMathAnswer != null) _edtMathAnswer.Text = "";
            }
        }

        private void InitAccelerometer()
        {
            _sensorManager = (SensorManager?)GetSystemService(SensorService);
            _accelerometer = _sensorManager?.GetDefaultSensor(SensorType.Accelerometer);
            if (_accelerometer != null)
                _sensorManager?.RegisterListener(this, _accelerometer, SensorDelay.Game);
            else
                _needShake = false;
        }

        public void OnAccuracyChanged(Sensor? sensor, SensorStatus accuracy) { }

        public void OnSensorChanged(SensorEvent? e)
        {
            if (!_needShake || e?.Values == null || e.Values.Count < 3) return;
            double g = Math.Sqrt(e.Values[0] * e.Values[0] + e.Values[1] * e.Values[1] + e.Values[2] * e.Values[2]) / SensorManager.GravityEarth;
            if (g > 2.2)
            {
                long now = Java.Lang.JavaSystem.CurrentTimeMillis();
                if (now - _lastShakeTime > 220)
                {
                    _lastShakeTime = now;
                    _shakeCount++;
                    if (_shakeCount >= _shakeTarget)
                    {
                        _needShake = false;
                        _sensorManager?.UnregisterListener(this);
                    }
                    RunOnUiThread(UpdateChallengeState);
                }
            }
        }

        private void UpdateChallengeState()
        {
            if (_txtShakeProgress != null)
                _txtShakeProgress.Text = _needShake ? $"الهزّات المنجزة: {_shakeCount} / {_shakeTarget}" : "✅ تم اجتياز تحدي الهزّ!";

            if (_btnScanQr != null && _qrVerified)
            {
                _btnScanQr.Text = "✅ تم مسح رمز QR بنجاح!";
                _btnScanQr.Enabled = false;
            }

            bool allDone = !_needMath && !_needShake && _qrVerified;
            if (allDone)
            {
                _txtStatus.Text = _isIronMode
                    ? "بارك الله فيك! اضغط لإيقاف المنبه وتوضأ للصلاة."
                    : "حيّ على الصلاة.. حيّ على الفلاح.";
                _btnDismiss.Enabled = true;
                _btnDismiss.Text = _isIronMode ? "🛑 إيقاف المنبه الآن" : "🛑 إيقاف الأذان";
                _btnDismiss.SetBackgroundColor(Color.ParseColor("#059669"));
            }
            else
            {
                _txtStatus.Text = "🔒 أزرار الصوت مقفلة! أكمل التحديات لإيقاف المنبه.";
            }
        }

        private void StopAlarmCompletely()
        {
            AppPrefs.SetAlarmCurrentlyRinging(this, false);
            StopService(new Intent(this, typeof(AlarmForegroundService)));

            if (_isIronMode && (_prayerId == PrayerId.Fajr || _prayerId == PrayerId.Manual))
            {
                AppPrefs.RecordFajrSuccess(this);
            }

            if (_isIronMode && !_isWakeupCheck && AppPrefs.IsWakeupCheckEnabled(this))
            {
                AlarmScheduler.ScheduleWakeupCheck(this, _prayerId, 5);
                Toast.MakeText(this, "تم الإيقاف! سيتم التحقق من استيقاظك بعد 5 دقائق.", ToastLength.Long)!.Show();
            }
            else if (_isWakeupCheck)
            {
                AlarmScheduler.CancelWakeupCheck(this);
            }

            if (_isIronMode && AppPrefs.IsPostAlarmAzkarEnabled(this))
            {
                int streak = AppPrefs.GetFajrStreak(this);
                new AlertDialog.Builder(this)
                    .SetTitle($"🌅 أذكار الاستيقاظ • سلسلة الالتزام: {streak} يوم")!
                    .SetMessage(AzkarData.WakeupAndAdhanAzkar)!
                    .SetCancelable(false)!
                    .SetPositiveButton("آمين — توكلت على الله", (s, e) => Finish())!
                    .Show();
            }
            else
            {
                Finish();
            }
        }

        protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
        {
            base.OnActivityResult(requestCode, resultCode, data);
            if (requestCode == ReqVerifyQr && resultCode == Result.Ok && data != null)
            {
                string? scanned = data.GetStringExtra("QR_VALUE");
                if (!string.IsNullOrEmpty(scanned) && scanned == AppPrefs.GetSavedQrCode(this))
                {
                    _qrVerified = true;
                    UpdateChallengeState();
                }
                else
                {
                    Toast.MakeText(this, "رمز QR غير مطابق للرمز المحفوظ!", ToastLength.Long)!.Show();
                }
            }
        }

        public override bool OnKeyDown(Keycode keyCode, KeyEvent? e)
        {
            if (_isIronMode && AppPrefs.IsVolumeButtonsLocked(this))
            {
                if (keyCode == Keycode.VolumeDown || keyCode == Keycode.VolumeUp ||
                    keyCode == Keycode.VolumeMute || keyCode == Keycode.HeadsetHook)
                {
                    Toast.MakeText(this, "🔒 أزرار الصوت مقفلة! أكمل التحدي لإيقاف المنبه.", ToastLength.Short)!.Show();
                    return true;
                }
            }
            if (_isIronMode && keyCode == Keycode.Back) return true;
            return base.OnKeyDown(keyCode, e);
        }

        public override bool DispatchKeyEvent(KeyEvent? e)
        {
            if (e != null && _isIronMode && AppPrefs.IsVolumeButtonsLocked(this))
            {
                if (e.KeyCode == Keycode.VolumeDown || e.KeyCode == Keycode.VolumeUp || e.KeyCode == Keycode.VolumeMute)
                    return true;
            }
            return base.DispatchKeyEvent(e);
        }

        protected override void OnDestroy()
        {
            _sensorManager?.UnregisterListener(this);
            base.OnDestroy();
        }

        private LinearLayout CreateChallengeBox(string titleText)
        {
            var box = new LinearLayout(this) { Orientation = Orientation.Vertical };
            box.SetBackgroundColor(Color.ParseColor(_isIronMode ? "#2D0A0A" : "#0F313D"));
            box.SetPadding(24, 20, 24, 20);
            var lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
            lp.SetMargins(0, 0, 0, 18);
            box.LayoutParameters = lp;

            var lbl = new TextView(this) { Text = titleText, TextSize = 16 };
            lbl.SetTextColor(Color.ParseColor("#FCD34D"));
            lbl.SetTypeface(null, TypefaceStyle.Bold);
            lbl.SetPadding(0, 0, 0, 12);
            box.AddView(lbl);
            return box;
        }
    }
}
