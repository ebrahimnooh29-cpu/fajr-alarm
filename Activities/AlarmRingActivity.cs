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
        DirectBootAware = true,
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
        private bool _isDismissedCleanly = false;
        private bool _isLaunchingQrScanner = false;

        private SensorManager? _sensorManager;
        private Sensor? _accelerometer;
        private Sensor? _stepDetector;

        private bool _needMath;
        private bool _needDhikr;
        private bool _needShake;
        private bool _needSteps;
        private bool _needQr;
        private string _targetDhikrPhrase = "";
        private string _overrideTitle = "";
        private TextView? _txtDhikrTarget;
        private EditText? _edtDhikrInput;
        private Button? _btnSubmitDhikr;

        private int _mathRemaining;
        private int _currentExpectedAnswer;

        private int _shakeCount;
        private int _shakeTarget;
        private long _lastShakeTime;

        private int _stepsCount;
        private int _stepsTarget;
        private long _lastFallbackStepTime;
        private bool _hasHardwareStepDetector = false;

        private bool _qrVerified;

        private TextView _txtStatus = null!;
        private TextView? _txtMathQuestion;
        private EditText? _edtMathAnswer;
        private Button? _btnSubmitMath;
        private TextView? _txtShakeProgress;
        private TextView? _txtStepsProgress;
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
            Window?.AddFlags(WindowManagerFlags.KeepScreenOn |
                             WindowManagerFlags.DismissKeyguard |
                             WindowManagerFlags.ShowWhenLocked |
                             WindowManagerFlags.TurnScreenOn);

            _prayerId = (PrayerId)(Intent?.GetIntExtra("PRAYER_ID", 0) ?? 0);
            _isIronMode = Intent?.GetBooleanExtra("IS_IRON", true) ?? true;
            _isWakeupCheck = Intent?.GetBooleanExtra("IS_WAKEUP_CHECK", false) ?? false;
            _overrideTitle = Intent?.GetStringExtra("OVERRIDE_TITLE") ?? "";

            if (_isIronMode)
            {
                _needMath = AppPrefs.IsMathChallengeEnabled(this);
                _needDhikr = !_isWakeupCheck && AppPrefs.IsDhikrChallengeEnabled(this);
                _needShake = AppPrefs.IsShakeChallengeEnabled(this);
                _needSteps = !_isWakeupCheck && AppPrefs.IsStepsChallengeEnabled(this);
                _needQr = !_isWakeupCheck && AppPrefs.IsQrChallengeEnabled(this);

                _mathRemaining = _isWakeupCheck ? 1 : AppPrefs.GetMathCount(this);
                _shakeTarget = _isWakeupCheck ? 15 : AppPrefs.GetShakeTarget(this);
                _stepsTarget = AppPrefs.GetStepsTarget(this);
                _qrVerified = !_needQr;
            }
            else
            {
                _needMath = false;
                _needDhikr = false;
                _needShake = false;
                _needSteps = false;
                _needQr = false;
                _qrVerified = true;
            }

            BuildRingUi();

            if (_needMath) GenerateNextMathProblem();
            if (_needShake || _needSteps) InitSensors();

            UpdateChallengeState();
        }

        private void BuildRingUi()
        {
            var scroll = new ScrollView(this);
            scroll.SetBackgroundColor(Color.ParseColor(_isIronMode ? "#1A0505" : "#071E26"));

            var root = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Vertical };
            root.SetPadding(36, 54, 36, 54);
            root.SetGravity(GravityFlags.CenterHorizontal);

            string titleText = !string.IsNullOrEmpty(_overrideTitle)
                ? _overrideTitle
                : (_isWakeupCheck
                    ? "⚠️ فحص الاستيقاظ! هل عدت للنوم؟"
                    : (_prayerId == PrayerId.Fajr ? "🕌 الصلاة خيرٌ من النوم!" : $"🕌 حان موعد {PrayerMeta.GetArabicName(_prayerId)}"));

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
            _txtStatus.SetPadding(0, 0, 0, 22);
            root.AddView(_txtStatus);

            if (_needMath)
            {
                var mathCard = CreateChallengeBox("🧮 تحدي الحساب السريع");

                _txtMathQuestion = new TextView(this) { TextSize = 26, Gravity = GravityFlags.Center };
                _txtMathQuestion.SetTextColor(Color.ParseColor("#38BDF8"));
                _txtMathQuestion.SetTypeface(null, TypefaceStyle.Bold);
                mathCard.AddView(_txtMathQuestion);

                _edtMathAnswer = new EditText(this)
                {
                    Hint = "اكتب الناتج هنا...",
                    InputType = InputTypes.ClassNumber | InputTypes.NumberFlagSigned,
                    KeyListener = Android.Text.Method.DigitsKeyListener.GetInstance("0123456789-"),
                    TextSize = 22,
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

            if (_needDhikr)
            {
                var rndD = new Random();
                _targetDhikrPhrase = DhikrChallengeCatalog.Phrases[rndD.Next(DhikrChallengeCatalog.Phrases.Length)];

                var dhikrCard = CreateChallengeBox("✍️ تحدي كتابة ذكر الاستيقاظ بدقة");

                _txtDhikrTarget = new TextView(this)
                {
                    Text = $"اكتب العبارة التالية:\n«{_targetDhikrPhrase}»",
                    TextSize = 18,
                    Gravity = GravityFlags.Center
                };
                _txtDhikrTarget.SetTextColor(Color.ParseColor("#34D399"));
                _txtDhikrTarget.SetTypeface(null, TypefaceStyle.Bold);
                dhikrCard.AddView(_txtDhikrTarget);

                _edtDhikrInput = new EditText(this)
                {
                    Hint = "اكتب الذكر هنا...",
                    TextSize = 18,
                    Gravity = GravityFlags.Center
                };
                _edtDhikrInput.SetTextColor(Color.White);
                _edtDhikrInput.SetHintTextColor(Color.Gray);
                dhikrCard.AddView(_edtDhikrInput);

                _btnSubmitDhikr = new Button(this) { Text = "تأكيد كتابة الذكر", TextSize = 16 };
                _btnSubmitDhikr.SetBackgroundColor(Color.ParseColor("#0F766E"));
                _btnSubmitDhikr.SetTextColor(Color.White);
                _btnSubmitDhikr.Click += (s, e) => CheckDhikrAnswer();
                dhikrCard.AddView(_btnSubmitDhikr);

                root.AddView(dhikrCard);
            }

            if (_needShake)
            {
                var shakeCard = CreateChallengeBox("📳 تحدي هزّ الهاتف بقوة");
                _txtShakeProgress = new TextView(this) { TextSize = 20, Gravity = GravityFlags.Center };
                _txtShakeProgress.SetTextColor(Color.ParseColor("#34D399"));
                _txtShakeProgress.SetTypeface(null, TypefaceStyle.Bold);
                shakeCard.AddView(_txtShakeProgress);
                root.AddView(shakeCard);
            }

            if (_needSteps)
            {
                var stepsCard = CreateChallengeBox("🚶 تحدي المشي (انهض وامشِ بالهاتف)");
                _txtStepsProgress = new TextView(this) { TextSize = 20, Gravity = GravityFlags.Center };
                _txtStepsProgress.SetTextColor(Color.ParseColor("#F59E0B"));
                _txtStepsProgress.SetTypeface(null, TypefaceStyle.Bold);
                stepsCard.AddView(_txtStepsProgress);
                root.AddView(stepsCard);
            }

            if (_needQr)
            {
                var qrCard = CreateChallengeBox("📷 تحدي مسح رمز QR");
                _btnScanQr = new Button(this) { Text = "فتح الكاميرا لمسح الرمز", TextSize = 16 };
                _btnScanQr.SetBackgroundColor(Color.ParseColor("#6366F1"));
                _btnScanQr.SetTextColor(Color.White);
                _btnScanQr.Click += (s, e) =>
                {
                    _isLaunchingQrScanner = true;
                    // إيقاف الفلاش مؤقتاً لإتاحة الكاميرا للماسح
                    var pauseFlash = new Intent(this, typeof(AlarmForegroundService));
                    pauseFlash.SetAction(AlarmForegroundService.ActionPauseFlash);
                    StartService(pauseFlash);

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
            var diff = AppPrefs.GetMathDifficulty(this);
            string expr;

            if (diff == MathDifficulty.Easy)
            {
                // سهل جداً: جمع أو طرح بسيط لرقمين
                if (rnd.Next(2) == 0)
                {
                    int a = rnd.Next(11, 45);
                    int b = rnd.Next(6, 29);
                    _currentExpectedAnswer = a + b;
                    expr = $"{a} + {b} = ؟";
                }
                else
                {
                    int a = rnd.Next(25, 65);
                    int b = rnd.Next(7, 24);
                    _currentExpectedAnswer = a - b;
                    expr = $"{a} - {b} = ؟";
                }
            }
            else if (diff == MathDifficulty.Medium)
            {
                // متوسط: ضرب رقمين بسيطين + رقم
                int a = rnd.Next(4, 10);
                int b = rnd.Next(3, 9);
                int c = rnd.Next(5, 25);
                _currentExpectedAnswer = (a * b) + c;
                expr = $"({a} × {b}) + {c} = ؟";
            }
            else
            {
                // صعب: معادلة مركبة
                int a = rnd.Next(12, 35);
                int b = rnd.Next(11, 29);
                int c = rnd.Next(3, 7);
                _currentExpectedAnswer = (a + b) * c;
                expr = $"({a} + {b}) × {c} = ؟";
            }

            if (_txtMathQuestion != null) _txtMathQuestion.Text = $"{expr}  (المتبقي: {_mathRemaining})";
            if (_edtMathAnswer != null) _edtMathAnswer.Text = "";
        }

        private void CheckDhikrAnswer()
        {
            string typed = DhikrChallengeCatalog.NormalizeArabic(_edtDhikrInput?.Text ?? "");
            string expected = DhikrChallengeCatalog.NormalizeArabic(_targetDhikrPhrase);
            if (!string.IsNullOrEmpty(typed) && typed == expected)
            {
                _needDhikr = false;
                if (_txtDhikrTarget != null) _txtDhikrTarget.Text = "✅ بارك الله فيك! تم إتمام الذكر.";
                if (_edtDhikrInput != null) _edtDhikrInput.Enabled = false;
                if (_btnSubmitDhikr != null) _btnSubmitDhikr.Enabled = false;
                UpdateChallengeState();
            }
            else
            {
                Toast.MakeText(this, "العبارة غير مطابقة! اكتبها كما هي ظاهرة أعلاه.", ToastLength.Short)!.Show();
            }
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

        private void InitSensors()
        {
            _sensorManager = (SensorManager?)GetSystemService(SensorService);
            _accelerometer = _sensorManager?.GetDefaultSensor(SensorType.Accelerometer);
            _stepDetector = _sensorManager?.GetDefaultSensor(SensorType.StepDetector);

            if (_accelerometer != null)
            {
                _sensorManager?.RegisterListener(this, _accelerometer, SensorDelay.Game);
            }
            else
            {
                _needShake = false;
            }

            if (_needSteps)
            {
                if (_stepDetector != null)
                {
                    _hasHardwareStepDetector = true;
                    _sensorManager?.RegisterListener(this, _stepDetector, SensorDelay.Normal);
                }
                else if (_accelerometer == null)
                {
                    _needSteps = false;
                }
            }
        }

        public void OnAccuracyChanged(Sensor? sensor, SensorStatus accuracy) { }

        public void OnSensorChanged(SensorEvent? e)
        {
            if (e?.Values == null || e.Sensor == null) return;

            if (e.Sensor.Type == SensorType.StepDetector && _needSteps)
            {
                _stepsCount++;
                if (_stepsCount >= _stepsTarget)
                {
                    _needSteps = false;
                    if (_stepDetector != null) _sensorManager?.UnregisterListener(this, _stepDetector);
                }
                RunOnUiThread(UpdateChallengeState);
                return;
            }

            if (e.Sensor.Type == SensorType.Accelerometer && e.Values.Count >= 3)
            {
                double g = Math.Sqrt(e.Values[0] * e.Values[0] + e.Values[1] * e.Values[1] + e.Values[2] * e.Values[2]) / SensorManager.GravityEarth;
                long now = Java.Lang.JavaSystem.CurrentTimeMillis();

                if (_needShake && g > 2.2 && (now - _lastShakeTime > 220))
                {
                    _lastShakeTime = now;
                    _shakeCount++;
                    if (_shakeCount >= _shakeTarget)
                    {
                        _needShake = false;
                    }
                    RunOnUiThread(UpdateChallengeState);
                }

                // احتياطي لعدّاد الخطوات إذا لم يدعم الجهاز حساس StepDetector
                if (_needSteps && !_hasHardwareStepDetector && g > 1.32 && g < 2.15 && (now - _lastFallbackStepTime > 420))
                {
                    _lastFallbackStepTime = now;
                    _stepsCount++;
                    if (_stepsCount >= _stepsTarget)
                    {
                        _needSteps = false;
                    }
                    RunOnUiThread(UpdateChallengeState);
                }

                if (!_needShake && (!_needSteps || _hasHardwareStepDetector) && _accelerometer != null)
                {
                    _sensorManager?.UnregisterListener(this, _accelerometer);
                }
            }
        }

        private void UpdateChallengeState()
        {
            if (_txtShakeProgress != null)
                _txtShakeProgress.Text = _needShake ? $"الهزّات المنجزة: {_shakeCount} / {_shakeTarget}" : "✅ تم اجتياز تحدي الهزّ!";

            if (_txtStepsProgress != null)
                _txtStepsProgress.Text = _needSteps ? $"الخطوات المنجزة: {_stepsCount} / {_stepsTarget}" : "✅ تم اجتياز تحدي المشي!";

            if (_btnScanQr != null && _qrVerified)
            {
                _btnScanQr.Text = "✅ تم مسح رمز QR بنجاح!";
                _btnScanQr.Enabled = false;
            }

            bool allDone = !_needMath && !_needDhikr && !_needShake && !_needSteps && _qrVerified;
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
                _txtStatus.Text = "🔒 أزرار الصوت وقائمة الإغلاق مقفلة! أكمل التحديات (لا توجد غفوة).";
            }
        }

        private void StopAlarmCompletely()
        {
            _isDismissedCleanly = true;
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

        // الحماية ضد إيقاف تشغيل الهاتف أو سحب ستارة الإشعارات أثناء الرنين
        public override void OnWindowFocusChanged(bool hasFocus)
        {
            base.OnWindowFocusChanged(hasFocus);
            if (!hasFocus && _isIronMode && !_isDismissedCleanly && !_isLaunchingQrScanner && AppPrefs.IsAntiPowerOffEnabled(this))
            {
                try
                {
                    // محاولة إغلاق نافذة إيقاف التشغيل / الحوارات النظامية
                    SendBroadcast(new Intent(Intent.ActionCloseSystemDialogs));
                }
                catch { }

                BringAlarmBackToFront();
            }
        }

        // منع الخروج عبر زر Home أو التطبيقات الحديثة قبل إتمام التحدي
        protected override void OnUserLeaveHint()
        {
            base.OnUserLeaveHint();
            if (_isIronMode && !_isDismissedCleanly && !_isLaunchingQrScanner && AppPrefs.IsAntiPowerOffEnabled(this))
            {
                BringAlarmBackToFront();
            }
        }

        private void BringAlarmBackToFront()
        {
            try
            {
                var i = new Intent(this, typeof(AlarmRingActivity));
                i.AddFlags(ActivityFlags.ReorderToFront | ActivityFlags.NewTask | ActivityFlags.SingleTop);
                StartActivity(i);
            }
            catch { }
        }

        protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
        {
            base.OnActivityResult(requestCode, resultCode, data);
            if (requestCode == ReqVerifyQr)
            {
                _isLaunchingQrScanner = false;
                var resumeFlash = new Intent(this, typeof(AlarmForegroundService));
                resumeFlash.SetAction(AlarmForegroundService.ActionResumeFlash);
                StartService(resumeFlash);

                if (resultCode == Result.Ok && data != null)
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
        }

        public override bool OnKeyDown(Keycode keyCode, KeyEvent? e)
        {
            if (_isIronMode && AppPrefs.IsVolumeButtonsLocked(this))
            {
                if (keyCode == Keycode.VolumeDown || keyCode == Keycode.VolumeUp || keyCode == Keycode.VolumeMute)
                {
                    Toast.MakeText(this, "🔒 أزرار الصوت مقفلة! أكمل التحدي لإيقاف المنبه.", ToastLength.Short)!.Show();
                    return true;
                }
            }
            if (_isIronMode && (keyCode == Keycode.Back || keyCode == Keycode.Power)) return true;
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
            var box = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Vertical };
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
