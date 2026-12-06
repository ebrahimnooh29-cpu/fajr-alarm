using System;
using System.Collections.Generic;
using System.Globalization;
using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Hardware;
using Android.Locations;
using Android.Media;
using Android.Media.Audiofx;
using Android.OS;
using Android.Provider;
using Android.Views;
using Android.Widget;
using FajrIronAlarm.Models;
using FajrIronAlarm.Utils;
using FajrIronAlarm.Views;

namespace FajrIronAlarm
{
    [Activity(
        Name = "com.yasser.fajrironalarm.MainActivity",
        Label = "منبه الفجر الحديدي",
        MainLauncher = true,
        Exported = true,
        ScreenOrientation = ScreenOrientation.Portrait)]
    public class MainActivity : Activity, ISensorEventListener
    {
        private const int ReqPickFajrAudio = 2001;
        private const int ReqPickOtherAudio = 2002;
        private const int ReqPickSinglePrayerAudio = 2003;
        private const int ReqScanSetQr = 2004;
        private const int ReqPermissions = 2005;

        private PrayerId _pendingAudioPrayer = PrayerId.Fajr;
        private int _activeTab = 0;

        private FrameLayout _tabContainer = null!;
        private View[] _tabViews = new View[4];
        private Button[] _tabButtons = new Button[4];

        private TextView _txtHijriDate = null!;
        private TextView _txtGregDate = null!;
        private TextView _txtNextPrayerName = null!;
        private TextView _txtNextCountdown = null!;
        private TextView _txtStreakBadge = null!;
        private LinearLayout _prayerListContainer = null!;

        private TextView _txtVolumePct = null!;
        private TextView _txtFajrAudioStatus = null!;
        private TextView _txtOtherAudioStatus = null!;
        private MediaPlayer? _previewPlayer;
        private LoudnessEnhancer? _previewBooster;

        private TextView _txtQrStatus = null!;
        private TextView _txtStreakSummary = null!;

        private QiblaCompassView _qiblaCompass = null!;
        private TextView _txtQiblaInfo = null!;
        private TextView _txtCoordsInfo = null!;
        private SensorManager? _sensorManager;
        private Sensor? _accelSensor;
        private Sensor? _magSensor;
        private float[]? _lastGravity;
        private float[]? _lastGeomagnetic;
        private float _currentAzimuth = 0f;

        private Handler _uiHandler = null!;
        private Java.Lang.IRunnable _countdownRunnable = null!;

        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);

            NotificationHelper.EnsureChannels(this);
            RequestInitialPermissions();
            BuildTabbedShell();

            _sensorManager = (SensorManager?)GetSystemService(SensorService);
            _accelSensor = _sensorManager?.GetDefaultSensor(SensorType.Accelerometer);
            _magSensor = _sensorManager?.GetDefaultSensor(SensorType.MagneticField);

            _uiHandler = new Handler(Looper.MainLooper!);
            _countdownRunnable = new Java.Lang.Runnable(() =>
            {
                UpdateLiveCountdown();
                _uiHandler.PostDelayed(_countdownRunnable, 1000);
            });

            SwitchTab(0);
            RefreshAllData();
            AlarmScheduler.ScheduleAll(this);
        }

        protected override void OnResume()
        {
            base.OnResume();
            RefreshAllData();
            _uiHandler.Post(_countdownRunnable);
            if (_activeTab == 3) RegisterCompassSensors();
        }

        protected override void OnPause()
        {
            base.OnPause();
            _uiHandler.RemoveCallbacks(_countdownRunnable);
            UnregisterCompassSensors();
            StopPreviewAudio();
        }

        private void RequestInitialPermissions()
        {
            if (Build.VERSION.SdkInt >= BuildVersionCodes.M)
            {
                var perms = new List<string>
                {
                    Manifest.Permission.Camera,
                    Manifest.Permission.AccessFineLocation,
                    Manifest.Permission.AccessCoarseLocation
                };
                if (Build.VERSION.SdkInt >= BuildVersionCodes.Q)
                {
                    perms.Add(Manifest.Permission.ActivityRecognition);
                }
                if (Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu)
                {
                    perms.Add(Manifest.Permission.PostNotifications);
                    perms.Add(Manifest.Permission.ReadMediaAudio);
                }
                else
                {
                    perms.Add(Manifest.Permission.ReadExternalStorage);
                }
                RequestPermissions(perms.ToArray(), ReqPermissions);
            }
        }

        private void BuildTabbedShell()
        {
            var outer = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Vertical };
            outer.SetBackgroundColor(Color.ParseColor("#071820"));

            _tabContainer = new FrameLayout(this);
            _tabContainer.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f);

            _tabViews[0] = BuildTabPrayers();
            _tabViews[1] = BuildTabAudio();
            _tabViews[2] = BuildTabChallenges();
            _tabViews[3] = BuildTabQiblaSettings();

            foreach (var v in _tabViews)
            {
                v.Visibility = ViewStates.Gone;
                _tabContainer.AddView(v);
            }

            outer.AddView(_tabContainer);

            var navBar = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Horizontal };
            navBar.SetBackgroundColor(Color.ParseColor("#0B222C"));
            navBar.SetPadding(8, 12, 8, 14);
            navBar.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);

            string[] labels = { "🕌\nالمواقيت", "🔊\nالصوتيات", "🛡️\nالتحديات", "🧭\nالقبلة والضبط" };
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                var btn = new Button(this)
                {
                    Text = labels[i],
                    TextSize = 12,
                    Gravity = GravityFlags.Center
                };
                btn.SetAllCaps(false);
                var bp = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f);
                bp.SetMargins(4, 0, 4, 0);
                btn.LayoutParameters = bp;
                btn.Click += (s, e) => SwitchTab(idx);
                _tabButtons[i] = btn;
                navBar.AddView(btn);
            }

            outer.AddView(navBar);
            SetContentView(outer);
        }

        private void SwitchTab(int index)
        {
            _activeTab = index;
            for (int i = 0; i < 4; i++)
            {
                _tabViews[i].Visibility = (i == index) ? ViewStates.Visible : ViewStates.Gone;
                _tabButtons[i].SetBackgroundColor(Color.ParseColor(i == index ? "#0F766E" : "#0B222C"));
                _tabButtons[i].SetTextColor(Color.ParseColor(i == index ? "#FBBF24" : "#94A3B8"));
            }

            RefreshAllData();
            if (index == 3) RegisterCompassSensors();
            else UnregisterCompassSensors();
        }

        // ==================== تبويب 1: المواقيت والصلوات الخمس ====================
        private View BuildTabPrayers()
        {
            var scroll = new ScrollView(this);
            var root = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Vertical };
            root.SetPadding(28, 36, 28, 36);

            var hero = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Vertical };
            hero.SetBackgroundColor(Color.ParseColor("#0E313D"));
            hero.SetPadding(28, 26, 28, 26);
            var hLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
            hLp.SetMargins(0, 0, 0, 22);
            hero.LayoutParameters = hLp;

            _txtHijriDate = new TextView(this) { TextSize = 18, Gravity = GravityFlags.Center };
            _txtHijriDate.SetTextColor(Color.ParseColor("#FBBF24"));
            _txtHijriDate.SetTypeface(null, TypefaceStyle.Bold);
            hero.AddView(_txtHijriDate);

            _txtGregDate = new TextView(this) { TextSize = 12, Gravity = GravityFlags.Center };
            _txtGregDate.SetTextColor(Color.ParseColor("#94A3B8"));
            _txtGregDate.SetPadding(0, 4, 0, 14);
            hero.AddView(_txtGregDate);

            _txtNextPrayerName = new TextView(this) { TextSize = 16, Gravity = GravityFlags.Center };
            _txtNextPrayerName.SetTextColor(Color.ParseColor("#38BDF8"));
            hero.AddView(_txtNextPrayerName);

            _txtNextCountdown = new TextView(this) { TextSize = 36, Gravity = GravityFlags.Center };
            _txtNextCountdown.SetTextColor(Color.White);
            _txtNextCountdown.SetTypeface(null, TypefaceStyle.Bold);
            _txtNextCountdown.SetPadding(0, 4, 0, 12);
            hero.AddView(_txtNextCountdown);

            _txtStreakBadge = new TextView(this) { TextSize = 13, Gravity = GravityFlags.Center };
            _txtStreakBadge.SetTextColor(Color.ParseColor("#34D399"));
            _txtStreakBadge.SetBackgroundColor(Color.ParseColor("#08242C"));
            _txtStreakBadge.SetPadding(16, 10, 16, 10);
            hero.AddView(_txtStreakBadge);

            root.AddView(hero);

            var hint = new TextView(this)
            {
                Text = "اضغط على أي صلاة لتخصيص نمط التنبيه (حديدي / آذان / إشعار صامت / معطّل) والنغمة والإقامة:",
                TextSize = 12
            };
            hint.SetTextColor(Color.ParseColor("#CBD5E1"));
            hint.SetPadding(4, 0, 4, 14);
            root.AddView(hint);

            _prayerListContainer = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Vertical };
            root.AddView(_prayerListContainer);

            var btnExtraAlarms = CreateButton("⏰ إدارة المنبهات الإضافية المتعددة وأيام الأسبوع", "#1E3A8A");
            btnExtraAlarms.Click += (s, e) => OpenExtraAlarmsDialog();
            root.AddView(btnExtraAlarms);

            var btnAzkar = CreateButton("🌅 أذكار الاستيقاظ والصباح ودعاء الأذان", "#0F766E");
            btnAzkar.Click += (s, e) => ShowAzkarDialog();
            root.AddView(btnAzkar);

            var btnTestIron = CreateButton("🔥 تجربة المنبه الحديدي الآن (الصوت المضخّم + الفلاش + التحديات)", "#DC2626");
            btnTestIron.Click += (s, e) => AlarmReceiver.StartAlarmService(this, PrayerId.Fajr, isIronMode: true, isWakeupCheck: false);
            root.AddView(btnTestIron);

            scroll.AddView(root);
            return scroll;
        }

        private void PopulatePrayerRows()
        {
            _prayerListContainer.RemoveAllViews();
            DateTime now = DateTime.Now;
            var times = GetTodayTimes(now);

            AddPrayerRow(PrayerId.Fajr, times.Fajr);
            AddInfoOnlyRow("☀️ الشروق", times.Sunrise, "وقت انتهاء صلاة الفجر");
            AddPrayerRow(PrayerId.Dhuhr, times.Dhuhr);
            AddPrayerRow(PrayerId.Asr, times.Asr);
            AddPrayerRow(PrayerId.Maghrib, times.Maghrib);
            AddPrayerRow(PrayerId.Isha, times.Isha);
            AddPrayerRow(PrayerId.LastThird, times.LastThirdOfNight);

            DateTime manualDt = new DateTime(now.Year, now.Month, now.Day, AppPrefs.GetManualHour(this), AppPrefs.GetManualMinute(this), 0);
            AddPrayerRow(PrayerId.Manual, manualDt);
        }

        private void AddInfoOnlyRow(string title, DateTime dt, string sub)
        {
            var row = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Horizontal };
            row.SetBackgroundColor(Color.ParseColor("#0A2029"));
            row.SetPadding(22, 16, 22, 16);
            var lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
            lp.SetMargins(0, 0, 0, 12);
            row.LayoutParameters = lp;

            var left = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Vertical };
            left.LayoutParameters = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f);

            var tvT = new TextView(this) { Text = title, TextSize = 15 };
            tvT.SetTextColor(Color.ParseColor("#FDE68A"));
            left.AddView(tvT);

            var tvS = new TextView(this) { Text = sub, TextSize = 11 };
            tvS.SetTextColor(Color.ParseColor("#94A3B8"));
            left.AddView(tvS);

            var tvTime = new TextView(this) { Text = dt.ToString("hh:mm tt"), TextSize = 16, Gravity = GravityFlags.CenterVertical };
            tvTime.SetTextColor(Color.ParseColor("#FDE68A"));

            row.AddView(left);
            row.AddView(tvTime);
            _prayerListContainer.AddView(row);
        }

        private void AddPrayerRow(PrayerId pid, DateTime baseTime)
        {
            var mode = AppPrefs.GetPrayerAlertMode(this, pid);
            int offset = AppPrefs.GetPrayerOffsetMinutes(this, pid);
            DateTime effectiveTime = pid == PrayerId.Manual ? baseTime : baseTime.AddMinutes(offset);

            var row = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Horizontal };
            row.SetBackgroundColor(Color.ParseColor(mode == AlertMode.IronAlarm ? "#241418" : "#112D38"));
            row.SetPadding(24, 20, 24, 20);
            var lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
            lp.SetMargins(0, 0, 0, 14);
            row.LayoutParameters = lp;

            var left = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Vertical };
            left.LayoutParameters = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f);

            var tvName = new TextView(this) { Text = PrayerMeta.GetArabicName(pid), TextSize = 17 };
            tvName.SetTextColor(Color.White);
            tvName.SetTypeface(null, TypefaceStyle.Bold);
            left.AddView(tvName);

            string extras = PrayerMeta.GetAlertModeLabel(mode);
            if (offset != 0 && pid != PrayerId.Manual) extras += $" • تعديل {(offset > 0 ? "+" : "")}{offset}د";
            if (pid != PrayerId.Manual && AppPrefs.IsPreAdhanEnabled(this, pid)) extras += $" • تمهيد {AppPrefs.GetPreAdhanMinutes(this, pid)}د";
            if ((int)pid <= 4 && AppPrefs.IsIqamahEnabled(this, pid)) extras += $" • إقامة {AppPrefs.GetIqamahMinutes(this, pid)}د";

            var tvSub = new TextView(this) { Text = extras, TextSize = 12 };
            tvSub.SetTextColor(Color.ParseColor(mode == AlertMode.IronAlarm ? "#FBBF24" : (mode == AlertMode.Disabled ? "#64748B" : "#34D399")));
            tvSub.SetPadding(0, 4, 0, 0);
            left.AddView(tvSub);

            var tvTime = new TextView(this)
            {
                Text = effectiveTime.ToString("hh:mm tt") + "\n⚙️ تعديل",
                TextSize = 15,
                Gravity = GravityFlags.Center
            };
            tvTime.SetTextColor(Color.ParseColor("#38BDF8"));
            tvTime.SetTypeface(null, TypefaceStyle.Bold);

            row.AddView(left);
            row.AddView(tvTime);
            row.Click += (s, e) => OpenPrayerConfigDialog(pid);
            _prayerListContainer.AddView(row);
        }

        private void OpenPrayerConfigDialog(PrayerId pid)
        {
            var scroll = new ScrollView(this);
            var box = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Vertical };
            box.SetPadding(36, 24, 36, 24);

            var lblMode = new TextView(this) { Text = "نمط التنبيه لهذه الصلاة:", TextSize = 15 };
            lblMode.SetTypeface(null, TypefaceStyle.Bold);
            box.AddView(lblMode);

            var rgMode = new RadioGroup(this);
            string[] modeTexts = {
                "🔇 معطّل (بدون صوت أو إشعار)",
                "🔔 إشعار صامت فقط",
                "🕌 صوت (آذان) + إشعار عادي",
                "🔥 منبه حديدي قسري (تجاوز عدم الإزعاج + تحديات)"
            };
            var currentMode = AppPrefs.GetPrayerAlertMode(this, pid);
            for (int i = 0; i < 4; i++)
            {
                var rb = new RadioButton(this) { Text = modeTexts[i], Id = 100 + i };
                rgMode.AddView(rb);
                if ((int)currentMode == i) rb.Checked = true;
            }
            box.AddView(rgMode);

            CheckBox[]? dayBoxes = null;
            if (pid == PrayerId.Manual)
            {
                var btnTime = new Button(this) { Text = $"🕒 تغيير الوقت ({AppPrefs.GetManualHour(this):D2}:{AppPrefs.GetManualMinute(this):D2})" };
                btnTime.Click += (s, e) =>
                {
                    new TimePickerDialog(this, (ts, ta) =>
                    {
                        AppPrefs.SetManualHour(this, ta.HourOfDay);
                        AppPrefs.SetManualMinute(this, ta.Minute);
                        btnTime.Text = $"🕒 تغيير الوقت ({ta.HourOfDay:D2}:{ta.Minute:D2})";
                    }, AppPrefs.GetManualHour(this), AppPrefs.GetManualMinute(this), false).Show();
                };
                box.AddView(btnTime);

                box.AddView(new TextView(this) { Text = "\nأيام تكرار المنبه اليدوي في الأسبوع:", TextSize = 14 });
                int curMask = AppPrefs.GetManualDaysMask(this);
                string[] dayNames = { "الأحد", "الإثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت" };
                dayBoxes = new CheckBox[7];
                for (int d = 0; d < 7; d++)
                {
                    var cb = new CheckBox(this)
                    {
                        Text = dayNames[d],
                        Checked = (curMask & (1 << d)) != 0
                    };
                    dayBoxes[d] = cb;
                    box.AddView(cb);
                }
            }

            int selectedOffset = AppPrefs.GetPrayerOffsetMinutes(this, pid);
            if (pid != PrayerId.Manual)
            {
                var lblOffset = new TextView(this)
                {
                    Text = "\nتعديل وقت الأذان (تقديم − / تأخير + بالدقائق):",
                    TextSize = 14
                };
                lblOffset.SetTypeface(null, TypefaceStyle.Bold);
                box.AddView(lblOffset);

                var stepperRow = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Horizontal };
                stepperRow.SetGravity(GravityFlags.CenterVertical);
                stepperRow.SetPadding(0, 10, 0, 6);

                var txtOffsetVal = new TextView(this)
                {
                    TextSize = 18,
                    Gravity = GravityFlags.Center
                };
                txtOffsetVal.SetTypeface(null, TypefaceStyle.Bold);
                txtOffsetVal.LayoutParameters = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1.4f);

                Action refreshOffsetLabel = () =>
                {
                    string sign = selectedOffset > 0 ? "+" : "";
                    txtOffsetVal.Text = $"{sign}{selectedOffset} د";
                    txtOffsetVal.SetTextColor(Color.ParseColor(
                        selectedOffset < 0 ? "#F59E0B" : (selectedOffset > 0 ? "#38BDF8" : "#10B981")));
                };
                refreshOffsetLabel();

                txtOffsetVal.Click += (s, e) =>
                {
                    selectedOffset = 0;
                    refreshOffsetLabel();
                };

                Button MakeStepBtn(string label, int delta, string hexBg)
                {
                    var b = new Button(this) { Text = label, TextSize = 15 };
                    b.SetAllCaps(false);
                    b.SetTextColor(Color.White);
                    b.SetBackgroundColor(Color.ParseColor(hexBg));
                    var blp = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f);
                    blp.SetMargins(4, 0, 4, 0);
                    b.LayoutParameters = blp;
                    b.Click += (s, e) =>
                    {
                        selectedOffset = Math.Clamp(selectedOffset + delta, -60, 60);
                        refreshOffsetLabel();
                    };
                    return b;
                }

                stepperRow.AddView(MakeStepBtn("−5", -5, "#7F1D1D"));
                stepperRow.AddView(MakeStepBtn("−1", -1, "#B91C1C"));
                stepperRow.AddView(txtOffsetVal);
                stepperRow.AddView(MakeStepBtn("+1", 1, "#0F766E"));
                stepperRow.AddView(MakeStepBtn("+5", 5, "#065F46"));
                box.AddView(stepperRow);

                var hintOff = new TextView(this)
                {
                    Text = "اضغط على الرقم في المنتصف لإرجاعه إلى 0 (المدى: −60 إلى +60 دقيقة)",
                    TextSize = 11,
                    Gravity = GravityFlags.Center
                };
                hintOff.SetTextColor(Color.Gray);
                box.AddView(hintOff);
            }

            Switch? swPre = null;
            EditText? edtPreMin = null;
            if (pid != PrayerId.Manual)
            {
                swPre = new Switch(this) { Text = "تفعيل تنبيه تمهيدي قبل الأذان", Checked = AppPrefs.IsPreAdhanEnabled(this, pid) };
                box.AddView(swPre);
                edtPreMin = new EditText(this)
                {
                    Hint = "الدقائق قبل الأذان (مثال: 15)",
                    Text = AppPrefs.GetPreAdhanMinutes(this, pid).ToString(),
                    InputType = Android.Text.InputTypes.ClassNumber
                };
                box.AddView(edtPreMin);
            }

            Switch? swIq = null;
            EditText? edtIqMin = null;
            if ((int)pid <= 4)
            {
                swIq = new Switch(this) { Text = "تفعيل تنبيه الإقامة بعد الأذان", Checked = AppPrefs.IsIqamahEnabled(this, pid) };
                box.AddView(swIq);
                edtIqMin = new EditText(this)
                {
                    Hint = "دقائق الإقامة بعد الأذان",
                    Text = AppPrefs.GetIqamahMinutes(this, pid).ToString(),
                    InputType = Android.Text.InputTypes.ClassNumber
                };
                box.AddView(edtIqMin);
            }

            var lblSound = new TextView(this) { Text = "\nالنغمة الخاصة بهذه الصلاة:", TextSize = 14 };
            lblSound.SetTypeface(null, TypefaceStyle.Bold);
            box.AddView(lblSound);

            var soundChoices = new List<string> { "الإعداد العام للتطبيق" };
            soundChoices.AddRange(SoundCatalog.SoundLabels);

            var spSound = new Spinner(this);
            spSound.Adapter = new ArrayAdapter<string>(this, Android.Resource.Layout.SimpleSpinnerDropDownItem, soundChoices);
            int curS = AppPrefs.GetPrayerSoundType(this, pid);
            spSound.SetSelection(Math.Clamp(curS + 1, 0, soundChoices.Count - 1));
            box.AddView(spSound);

            var btnPickSingle = new Button(this) { Text = "📂 اختيار ملف MP3 خاص بهذه الصلاة من الهاتف" };
            btnPickSingle.Click += (s, e) =>
            {
                _pendingAudioPrayer = pid;
                LaunchAudioPicker(ReqPickSinglePrayerAudio);
            };
            box.AddView(btnPickSingle);

            scroll.AddView(box);

            new AlertDialog.Builder(this)
                .SetTitle($"⚙️ إعدادات {PrayerMeta.GetArabicName(pid)}")!
                .SetView(scroll)!
                .SetPositiveButton("💾 حفظ", (s, e) =>
                {
                    int chosenMode = rgMode.CheckedRadioButtonId - 100;
                    if (chosenMode >= 0 && chosenMode <= 3)
                        AppPrefs.SetPrayerAlertMode(this, pid, (AlertMode)chosenMode);

                    if (pid == PrayerId.Manual && dayBoxes != null)
                    {
                        int mask = 0;
                        for (int d = 0; d < 7; d++)
                            if (dayBoxes[d].Checked) mask |= (1 << d);
                        AppPrefs.SetManualDaysMask(this, mask == 0 ? 127 : mask);
                    }

                    if (pid != PrayerId.Manual)
                        AppPrefs.SetPrayerOffsetMinutes(this, pid, Math.Clamp(selectedOffset, -60, 60));

                    if (swPre != null) AppPrefs.SetPreAdhanEnabled(this, pid, swPre.Checked);
                    if (edtPreMin != null && int.TryParse(edtPreMin.Text, out int pm))
                        AppPrefs.SetPreAdhanMinutes(this, pid, Math.Clamp(pm, 1, 60));

                    if (swIq != null) AppPrefs.SetIqamahEnabled(this, pid, swIq.Checked);
                    if (edtIqMin != null && int.TryParse(edtIqMin.Text, out int iqm))
                        AppPrefs.SetIqamahMinutes(this, pid, Math.Clamp(iqm, 1, 60));

                    AppPrefs.SetPrayerSoundType(this, pid, spSound.SelectedItemPosition - 1);

                    AlarmScheduler.ScheduleAll(this);
                    RefreshAllData();
                    Toast.MakeText(this, $"تم حفظ إعدادات {PrayerMeta.GetArabicName(pid)}", ToastLength.Short)!.Show();
                })!
                .SetNegativeButton("إلغاء", (s, e) => { })!
                .Show();
        }

        // ==================== تبويب 2: الصوتيات الـ 5 المدمجة والتضخيم ====================
        private View BuildTabAudio()
        {
            var scroll = new ScrollView(this);
            var root = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Vertical };
            root.SetPadding(28, 36, 28, 36);

            var cardVol = CreateCard("🔊 قوة الصوت والتضخيم الرقمي وقفل الأزرار");

            _txtVolumePct = new TextView(this) { TextSize = 15 };
            _txtVolumePct.SetTextColor(Color.ParseColor("#FBBF24"));
            _txtVolumePct.SetTypeface(null, TypefaceStyle.Bold);
            cardVol.AddView(_txtVolumePct);

            var seekVol = new SeekBar(this) { Max = 90, Progress = Math.Max(0, AppPrefs.GetForcedVolumePercent(this) - 10) };
            seekVol.ProgressChanged += (s, e) =>
            {
                int pct = e.Progress + 10;
                AppPrefs.SetForcedVolumePercent(this, pct);
                _txtVolumePct.Text = $"مستوى صوت المنبه الحديدي: {pct}% (مستقل عن صوت الجهاز)";
            };
            cardVol.AddView(seekVol);

            cardVol.AddView(CreateSwitch("تفعيل مضخّم الصوت الرقمي (+40% Loudness Booster)", AppPrefs.IsLoudnessBoosterEnabled(this), v => AppPrefs.SetLoudnessBoosterEnabled(this, v)));
            cardVol.AddView(CreateSwitch("قفل أزرار رفع وخفض الصوت أثناء الرنين الحديدي", AppPrefs.IsVolumeButtonsLocked(this), v => AppPrefs.SetVolumeButtonsLocked(this, v)));
            cardVol.AddView(CreateSwitch("التصعيد الذكي (يبدأ بالصوت المختار ثم يتحول للجرس الحديدي 100% بعد 45 ثانية)", AppPrefs.IsAudioEscalationEnabled(this), v => AppPrefs.SetAudioEscalationEnabled(this, v)));
            root.AddView(cardVol);

            // نغمة الفجر الافتراضية (5 نماذج مدمجة + ملف خارجي)
            var cardFajrSound = CreateCard("🕌 صوت صلاة الفجر والمنبه اليدوي (مكتفٍ ذاتياً)");
            var rgFajr = new RadioGroup(this);
            for (int i = 0; i < SoundCatalog.SoundLabels.Length; i++)
            {
                var rb = new RadioButton(this) { Text = SoundCatalog.SoundLabels[i], Id = 600 + i, TextSize = 13 };
                rb.SetTextColor(Color.ParseColor("#E2E8F0"));
                rgFajr.AddView(rb);
                if (AppPrefs.GetDefaultFajrSoundType(this) == i) rb.Checked = true;
            }
            rgFajr.CheckedChange += (s, e) =>
            {
                int idx = e.CheckedId - 600;
                if (idx >= 0 && idx < SoundCatalog.SoundLabels.Length) AppPrefs.SetDefaultFajrSoundType(this, idx);
            };
            cardFajrSound.AddView(rgFajr);

            _txtFajrAudioStatus = new TextView(this) { TextSize = 12 };
            _txtFajrAudioStatus.SetTextColor(Color.ParseColor("#94A3B8"));
            cardFajrSound.AddView(_txtFajrAudioStatus);

            var btnPickFajr = CreateButton("📂 اختيار ملف MP3 إضافي للفجر من الهاتف", "#0F766E");
            btnPickFajr.Click += (s, e) => LaunchAudioPicker(ReqPickFajrAudio);
            cardFajrSound.AddView(btnPickFajr);
            root.AddView(cardFajrSound);

            // نغمة بقية الصلوات
            var cardOtherSound = CreateCard("🕌 صوت بقية الصلوات (الظهر، العصر، المغرب، العشاء)");
            var rgOther = new RadioGroup(this);
            for (int i = 0; i < SoundCatalog.SoundLabels.Length; i++)
            {
                var rb = new RadioButton(this) { Text = SoundCatalog.SoundLabels[i], Id = 700 + i, TextSize = 13 };
                rb.SetTextColor(Color.ParseColor("#E2E8F0"));
                rgOther.AddView(rb);
                if (AppPrefs.GetDefaultOtherSoundType(this) == i) rb.Checked = true;
            }
            rgOther.CheckedChange += (s, e) =>
            {
                int idx = e.CheckedId - 700;
                if (idx >= 0 && idx < SoundCatalog.SoundLabels.Length) AppPrefs.SetDefaultOtherSoundType(this, idx);
            };
            cardOtherSound.AddView(rgOther);

            _txtOtherAudioStatus = new TextView(this) { TextSize = 12 };
            _txtOtherAudioStatus.SetTextColor(Color.ParseColor("#94A3B8"));
            cardOtherSound.AddView(_txtOtherAudioStatus);

            var btnPickOther = CreateButton("📂 اختيار ملف MP3 إضافي لبقية الصلوات", "#1E3A8A");
            btnPickOther.Click += (s, e) => LaunchAudioPicker(ReqPickOtherAudio);
            cardOtherSound.AddView(btnPickOther);
            root.AddView(cardOtherSound);

            // معاينة النماذج الـ 5 المدمجة
            var cardPreview = CreateCard("🎧 معاينة فورية للنماذج الصوتية الـ 5 المدمجة");
            string[] previewColors = { "#B45309", "#0F766E", "#1D4ED8", "#6D28D9", "#991B1B" };
            for (int i = 0; i < SoundCatalog.BuiltInResourceNames.Length; i++)
            {
                int modelIdx = i;
                var btnP = CreateButton("▶️ " + SoundCatalog.SoundLabels[i], previewColors[i]);
                btnP.Click += (s, e) => PreviewBuiltInModel(modelIdx);
                cardPreview.AddView(btnP);
            }

            var btnStopP = CreateButton("⏹️ إيقاف المعاينة", "#374151");
            btnStopP.Click += (s, e) => StopPreviewAudio();
            cardPreview.AddView(btnStopP);
            root.AddView(cardPreview);

            scroll.AddView(root);
            return scroll;
        }

        // ==================== تبويب 3: التحديات والحماية والإحصائيات ====================
        private View BuildTabChallenges()
        {
            var scroll = new ScrollView(this);
            var root = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Vertical };
            root.SetPadding(28, 36, 28, 36);

            var cardStreak = CreateCard("🏆 سجل الالتزام بصلاة الفجر");
            _txtStreakSummary = new TextView(this) { TextSize = 15 };
            _txtStreakSummary.SetTextColor(Color.ParseColor("#34D399"));
            cardStreak.AddView(_txtStreakSummary);
            root.AddView(cardStreak);

            var cardCh = CreateCard("🛡️ تحديات إيقاف المنبه الحديدي (بدون غفوة)");
            cardCh.AddView(CreateSwitch("تحدي المسائل الحسابية (3 مسائل)", AppPrefs.IsMathChallengeEnabled(this), v => AppPrefs.SetMathChallengeEnabled(this, v)));

            var lblDiff = new TextView(this) { Text = "مستوى صعوبة المسائل الحسابية:", TextSize = 13 };
            lblDiff.SetTextColor(Color.ParseColor("#CBD5E1"));
            cardCh.AddView(lblDiff);

            var spDiff = new Spinner(this);
            spDiff.Adapter = new ArrayAdapter<string>(this, Android.Resource.Layout.SimpleSpinnerDropDownItem,
                new[] {
                    "سهل جداً — جمع أو طرح بسيط (مثال: 18 + 14)",
                    "متوسط — ضرب بسيط + جمع (مثال: 7 × 8 + 12)",
                    "صعب — معادلة مركبة (مثال: (14 + 12) × 4)"
                });
            spDiff.SetSelection((int)AppPrefs.GetMathDifficulty(this));
            spDiff.ItemSelected += (s, e) =>
            {
                if ((int)AppPrefs.GetMathDifficulty(this) != e.Position)
                    AppPrefs.SetMathDifficulty(this, (MathDifficulty)e.Position);
            };
            cardCh.AddView(spDiff);

            cardCh.AddView(CreateSwitch("تحدي كتابة ذكر الاستيقاظ بدقة (مثال: الصلاة خير من النوم)", AppPrefs.IsDhikrChallengeEnabled(this), v => AppPrefs.SetDhikrChallengeEnabled(this, v)));
            cardCh.AddView(CreateSwitch("تحدي هزّ الهاتف بقوة (30 هزّة)", AppPrefs.IsShakeChallengeEnabled(this), v => AppPrefs.SetShakeChallengeEnabled(this, v)));
            cardCh.AddView(CreateSwitch("تحدي المشي بالهاتف (20 خطوة فعلية)", AppPrefs.IsStepsChallengeEnabled(this), v => AppPrefs.SetStepsChallengeEnabled(this, v)));
            cardCh.AddView(CreateSwitch("تحدي مسح رمز QR (خارج الغرفة)", AppPrefs.IsQrChallengeEnabled(this), v => AppPrefs.SetQrChallengeEnabled(this, v)));

            _txtQrStatus = new TextView(this) { TextSize = 12 };
            _txtQrStatus.SetTextColor(Color.ParseColor("#FBBF24"));
            cardCh.AddView(_txtQrStatus);

            var btnRegQr = CreateButton("📷 تسجيل رمز QR خاص بالكاميرا", "#4338CA");
            btnRegQr.Click += (s, e) =>
            {
                var i = new Intent(this, typeof(QrScannerActivity));
                i.PutExtra("MODE", "REGISTER");
                StartActivityForResult(i, ReqScanSetQr);
            };
            cardCh.AddView(btnRegQr);
            root.AddView(cardCh);

            var cardShield = CreateCard("🔒 الحماية القصوى ضد التلاعب والإطفاء");
            cardShield.AddView(CreateSwitch("تشغيل فلاش الكاميرا المتقطع (Strobe Light) مع الرنين", AppPrefs.IsFlashStrobeEnabled(this), v => AppPrefs.SetFlashStrobeEnabled(this, v)));
            cardShield.AddView(CreateSwitch("حجب قائمة إيقاف التشغيل والعودة الفورية + استئناف بعد إعادة التشغيل", AppPrefs.IsAntiPowerOffEnabled(this), v => AppPrefs.SetAntiPowerOffEnabled(this, v)));
            cardShield.AddView(CreateSwitch("فحص الاستيقاظ بعد 5 دقائق (يعيد الرنين إذا عدت للنوم)", AppPrefs.IsWakeupCheckEnabled(this), v => AppPrefs.SetWakeupCheckEnabled(this, v)));
            cardShield.AddView(CreateSwitch("حماية ضد الإغلاق القسري من الخلفية", AppPrefs.IsAntiKillEnabled(this), v => AppPrefs.SetAntiKillEnabled(this, v)));
            root.AddView(cardShield);

            var cardExtras = CreateCard("✨ ميزات إضافية ذكية");
            cardExtras.AddView(CreateSwitch("إشعار ثابت في الشريط العلوي للصلاة القادمة والتاريخ الهجري", AppPrefs.IsPersistentNotifEnabled(this), v =>
            {
                AppPrefs.SetPersistentNotifEnabled(this, v);
                NotificationHelper.UpdatePersistentNotification(this);
            }));

            cardExtras.AddView(CreateSwitch("عرض أذكار الاستيقاظ تلقائياً بعد إيقاف المنبه", AppPrefs.IsPostAlarmAzkarEnabled(this), v => AppPrefs.SetPostAlarmAzkarEnabled(this, v)));

            cardExtras.AddView(CreateSwitch("الوضع الصامت التلقائي في المسجد وقت الإقامة (20 دقيقة)", AppPrefs.IsMosqueAutoSilentEnabled(this), v =>
            {
                AppPrefs.SetMosqueAutoSilentEnabled(this, v);
                AlarmScheduler.ScheduleAll(this);
                if (v) EnsureDndPolicyPermission();
            }));
            root.AddView(cardExtras);

            // وضع رمضان المبارك (السحور والإمساك)
            var cardRamadan = CreateCard("🌙 وضع رمضان المبارك (السحور والإمساك)");
            cardRamadan.AddView(CreateSwitch("تفعيل منبه السحور الحديدي (قبل الفجر بـ 50 دقيقة)", AppPrefs.IsRamadanSuhoorEnabled(this), v =>
            {
                AppPrefs.SetRamadanSuhoorEnabled(this, v);
                AlarmScheduler.ScheduleAll(this);
            }));
            cardRamadan.AddView(CreateSwitch("تفعيل تنبيه الإمساك (قبل الفجر بـ 10 دقائق)", AppPrefs.IsRamadanImsakEnabled(this), v =>
            {
                AppPrefs.SetRamadanImsakEnabled(this, v);
                AlarmScheduler.ScheduleAll(this);
            }));
            root.AddView(cardRamadan);

            // النسخ الاحتياطي للإعدادات وسجل الالتزام
            var cardBackup = CreateCard("💾 النسخ الاحتياطي للإعدادات وسجل الالتزام (JSON)");
            var btnExport = CreateButton("📤 تصدير نسخة احتياطية لإعداداتي وسجل الفجر", "#0F766E");
            btnExport.Click += (s, e) => ShowExportBackupDialog();
            cardBackup.AddView(btnExport);

            var btnImport = CreateButton("📥 استعادة الإعدادات من نص JSON محفوظ", "#374151");
            btnImport.Click += (s, e) => ShowImportBackupDialog();
            cardBackup.AddView(btnImport);
            root.AddView(cardBackup);

            scroll.AddView(root);
            return scroll;
        }

        // ==================== تبويب 4: بوصلة القبلة والموقع والإعدادات ====================
        private View BuildTabQiblaSettings()
        {
            var scroll = new ScrollView(this);
            var root = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Vertical };
            root.SetPadding(28, 36, 28, 36);

            var cardQibla = CreateCard("🧭 بوصلة القبلة (تعمل بدون إنترنت)");
            _txtQiblaInfo = new TextView(this) { TextSize = 14, Gravity = GravityFlags.Center };
            _txtQiblaInfo.SetTextColor(Color.ParseColor("#FBBF24"));
            _txtQiblaInfo.SetPadding(0, 0, 0, 12);
            cardQibla.AddView(_txtQiblaInfo);

            _qiblaCompass = new QiblaCompassView(this);
            _qiblaCompass.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 560);
            cardQibla.AddView(_qiblaCompass);
            root.AddView(cardQibla);

            var cardLoc = CreateCard("📍 الموقع وطريقة الحساب والتاريخ الهجري");
            _txtCoordsInfo = new TextView(this) { TextSize = 13 };
            _txtCoordsInfo.SetTextColor(Color.ParseColor("#CBD5E1"));
            cardLoc.AddView(_txtCoordsInfo);

            var lblCity = new TextView(this) { Text = "\nاختر مدينتك من القائمة الجاهزة (بدون إنترنت أو GPS):", TextSize = 14 };
            lblCity.SetTextColor(Color.White);
            cardLoc.AddView(lblCity);

            var cityNames = new List<string> { "-- اختر مدينة لتطبيق إحداثياتها فوراً --" };
            foreach (var c in CityCatalog.Presets) cityNames.Add(c.Name);

            var spCity = new Spinner(this);
            spCity.Adapter = new ArrayAdapter<string>(this, Android.Resource.Layout.SimpleSpinnerDropDownItem, cityNames);
            spCity.ItemSelected += (s, e) =>
            {
                if (e.Position > 0 && e.Position <= CityCatalog.Presets.Length)
                {
                    var chosen = CityCatalog.Presets[e.Position - 1];
                    AppPrefs.SetLatitude(this, chosen.Latitude);
                    AppPrefs.SetLongitude(this, chosen.Longitude);
                    AppPrefs.SetCalcMethod(this, chosen.RecommendedMethod);
                    AlarmScheduler.ScheduleAll(this);
                    RefreshAllData();
                    Toast.MakeText(this, $"تم ضبط الموقع على: {chosen.Name}", ToastLength.Short)!.Show();
                }
            };
            cardLoc.AddView(spCity);

            var btnGps = CreateButton("🛰️ تحديث الموقع تلقائياً من GPS أو إدخاله يدوياً", "#0F766E");
            btnGps.Click += (s, e) => UpdateLocationFromGps();
            cardLoc.AddView(btnGps);

            var lblMethod = new TextView(this) { Text = "\nطريقة حساب المواقيت:", TextSize = 14 };
            lblMethod.SetTextColor(Color.White);
            cardLoc.AddView(lblMethod);

            var spMethod = new Spinner(this);
            string[] methods = {
                "رابطة العالم الإسلامي (معتمد في اليمن - 18°/17°)",
                "تقويم أم القرى (السعودية - 18.5° / 90د)",
                "الهيئة المصرية العامة للمساحة",
                "جامعة العلوم الإسلامية بكراتشي"
            };
            spMethod.Adapter = new ArrayAdapter<string>(this, Android.Resource.Layout.SimpleSpinnerDropDownItem, methods);
            spMethod.SetSelection((int)AppPrefs.GetCalcMethod(this));
            spMethod.ItemSelected += (s, e) =>
            {
                if ((int)AppPrefs.GetCalcMethod(this) != e.Position)
                {
                    AppPrefs.SetCalcMethod(this, (CalcMethod)e.Position);
                    AlarmScheduler.ScheduleAll(this);
                    RefreshAllData();
                }
            };
            cardLoc.AddView(spMethod);

            var lblAsr = new TextView(this) { Text = "\nمذهب صلاة العصر:", TextSize = 14 };
            lblAsr.SetTextColor(Color.White);
            cardLoc.AddView(lblAsr);

            var spAsr = new Spinner(this);
            spAsr.Adapter = new ArrayAdapter<string>(this, Android.Resource.Layout.SimpleSpinnerDropDownItem,
                new[] { "الشافعي والمالكي والحنبلي (الجمهور)", "المذهب الحنفي" });
            spAsr.SetSelection(AppPrefs.GetAsrSchool(this));
            spAsr.ItemSelected += (s, e) =>
            {
                if (AppPrefs.GetAsrSchool(this) != e.Position)
                {
                    AppPrefs.SetAsrSchool(this, e.Position);
                    AlarmScheduler.ScheduleAll(this);
                    RefreshAllData();
                }
            };
            cardLoc.AddView(spAsr);

            var lblHijri = new TextView(this) { Text = "\nتصحيح التاريخ الهجري حسب رؤية الهلال:", TextSize = 14 };
            lblHijri.SetTextColor(Color.White);
            cardLoc.AddView(lblHijri);

            var spHijri = new Spinner(this);
            spHijri.Adapter = new ArrayAdapter<string>(this, Android.Resource.Layout.SimpleSpinnerDropDownItem,
                new[] { "-2 يوم", "-1 يوم", "0 (الافتراضي)", "+1 يوم", "+2 يوم" });
            spHijri.SetSelection(AppPrefs.GetHijriOffset(this) + 2);
            spHijri.ItemSelected += (s, e) =>
            {
                int newOff = e.Position - 2;
                if (AppPrefs.GetHijriOffset(this) != newOff)
                {
                    AppPrefs.SetHijriOffset(this, newOff);
                    NotificationHelper.UpdatePersistentNotification(this);
                    RefreshAllData();
                }
            };
            cardLoc.AddView(spHijri);
            root.AddView(cardLoc);

            var cardPerms = CreateCard("⚙️ صلاحيات النظام الأساسية");
            var btnBat = CreateButton("🔋 استثناء التطبيق من توفير البطارية", "#1E3A8A");
            btnBat.Click += (s, e) => OpenBatterySettings();
            cardPerms.AddView(btnBat);

            var btnExact = CreateButton("⏰ السماح بالمنبهات الدقيقة (أندرويد 12+)", "#1E3A8A");
            btnExact.Click += (s, e) => OpenExactAlarmSettings();
            cardPerms.AddView(btnExact);

            var btnDnd = CreateButton("🔕 صلاحية عدم الإزعاج (للوضع الصامت في المسجد)", "#1E3A8A");
            btnDnd.Click += (s, e) => EnsureDndPolicyPermission();
            cardPerms.AddView(btnDnd);
            root.AddView(cardPerms);

            scroll.AddView(root);
            return scroll;
        }

        // ==================== تحديث البيانات والعد التنازلي ====================
        private DailyPrayerTimes GetTodayTimes(DateTime now)
        {
            double lat = AppPrefs.GetLatitude(this);
            double lng = AppPrefs.GetLongitude(this);
            double tz = TimeZoneInfo.Local.GetUtcOffset(now).TotalHours;
            return PrayerTimesCalculator.Calculate(now, lat, lng, tz, AppPrefs.GetCalcMethod(this), AppPrefs.GetAsrSchool(this));
        }

        private void RefreshAllData()
        {
            DateTime now = DateTime.Now;
            _txtHijriDate.Text = HijriDateHelper.GetFormattedHijriDate(now, AppPrefs.GetHijriOffset(this));
            _txtGregDate.Text = now.ToString("yyyy/MM/dd • dddd", new CultureInfo("ar-SA"));

            int streak = AppPrefs.GetFajrStreak(this);
            int best = AppPrefs.GetBestFajrStreak(this);
            int total = AppPrefs.GetTotalFajrCount(this);
            _txtStreakBadge.Text = $"🔥 سلسلة الالتزام بالفجر: {streak} يوم متتالي (الأعلى: {best})";
            _txtStreakSummary.Text = $"• الأيام المتتالية حالياً: {streak} يوم\n• أطول سلسلة التزام: {best} يوم\n• إجمالي مرات إتمام تحدي الفجر: {total} مرة";

            PopulatePrayerRows();
            UpdateLiveCountdown();

            _txtVolumePct.Text = $"مستوى صوت المنبه الحديدي: {AppPrefs.GetForcedVolumePercent(this)}% (مستقل عن صوت الجهاز)";

            string fUri = AppPrefs.GetDefaultFajrAudioUri(this);
            _txtFajrAudioStatus.Text = string.IsNullOrEmpty(fUri) ? "الأصوات الـ 5 مدمجة وجاهزة بدون إنترنت" : $"ملف إضافي للفجر: {Android.Net.Uri.Parse(fUri)?.LastPathSegment}";

            string oUri = AppPrefs.GetDefaultOtherAudioUri(this);
            _txtOtherAudioStatus.Text = string.IsNullOrEmpty(oUri) ? "الأصوات الـ 5 مدمجة وجاهزة بدون إنترنت" : $"ملف إضافي للصلوات: {Android.Net.Uri.Parse(oUri)?.LastPathSegment}";

            _txtQrStatus.Text = $"رمز QR المسجّل حالياً: {AppPrefs.GetSavedQrCode(this)}";

            double lat = AppPrefs.GetLatitude(this);
            double lng = AppPrefs.GetLongitude(this);
            double qibla = PrayerTimesCalculator.CalculateQiblaBearing(lat, lng);
            _txtCoordsInfo.Text = $"خط العرض: {lat:F4} | خط الطول: {lng:F4}";
            _txtQiblaInfo.Text = $"زاوية القبلة من الشمال: {qibla:F1}° • حرّك الهاتف حتى يتحول الإطار للأخضر";
            _qiblaCompass.UpdateAngles(_currentAzimuth, (float)qibla);
        }

        private void UpdateLiveCountdown()
        {
            DateTime now = DateTime.Now;
            double lat = AppPrefs.GetLatitude(this);
            double lng = AppPrefs.GetLongitude(this);
            double tz = TimeZoneInfo.Local.GetUtcOffset(now).TotalHours;
            var method = AppPrefs.GetCalcMethod(this);
            int asr = AppPrefs.GetAsrSchool(this);

            var today = PrayerTimesCalculator.Calculate(now, lat, lng, tz, method, asr);
            var (nextId, nextTime) = NotificationHelper.FindNextPrayer(this, today, now, lat, lng, tz, method, asr);
            TimeSpan rem = nextTime - now;
            if (rem < TimeSpan.Zero) rem = TimeSpan.Zero;

            _txtNextPrayerName.Text = $"الصلاة القادمة: {PrayerMeta.GetArabicName(nextId)} ({nextTime:hh:mm tt})";
            _txtNextCountdown.Text = $"{(int)rem.TotalHours:D2}:{rem.Minutes:D2}:{rem.Seconds:D2}";
        }

        // ==================== حساسات بوصلة القبلة ====================
        private void RegisterCompassSensors()
        {
            if (_accelSensor != null) _sensorManager?.RegisterListener(this, _accelSensor, SensorDelay.Ui);
            if (_magSensor != null) _sensorManager?.RegisterListener(this, _magSensor, SensorDelay.Ui);
        }

        private void UnregisterCompassSensors() => _sensorManager?.UnregisterListener(this);

        public void OnAccuracyChanged(Sensor? sensor, SensorStatus accuracy) { }

        public void OnSensorChanged(SensorEvent? e)
        {
            if (e?.Values == null || e.Sensor == null) return;
            if (e.Sensor.Type == SensorType.Accelerometer)
                _lastGravity = new[] { e.Values[0], e.Values[1], e.Values[2] };
            else if (e.Sensor.Type == SensorType.MagneticField)
                _lastGeomagnetic = new[] { e.Values[0], e.Values[1], e.Values[2] };

            if (_lastGravity != null && _lastGeomagnetic != null)
            {
                float[] r = new float[9];
                float[] iMat = new float[9];
                if (SensorManager.GetRotationMatrix(r, iMat, _lastGravity, _lastGeomagnetic))
                {
                    float[] orient = new float[3];
                    SensorManager.GetOrientation(r, orient);
                    float deg = (float)(orient[0] * 180.0 / Math.PI);
                    deg = (deg + 360f) % 360f;
                    _currentAzimuth = deg;

                    double qibla = PrayerTimesCalculator.CalculateQiblaBearing(AppPrefs.GetLatitude(this), AppPrefs.GetLongitude(this));
                    _qiblaCompass.UpdateAngles(_currentAzimuth, (float)qibla);
                }
            }
        }

        // ==================== المعاينة والأدوات ====================
        private void LaunchAudioPicker(int reqCode)
        {
            var intent = new Intent(Intent.ActionOpenDocument);
            intent.AddCategory(Intent.CategoryOpenable);
            intent.SetType("audio/*");
            intent.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantPersistableUriPermission);
            StartActivityForResult(intent, reqCode);
        }

        protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
        {
            base.OnActivityResult(requestCode, resultCode, data);
            if (resultCode != Result.Ok || data == null) return;

            if ((requestCode == ReqPickFajrAudio || requestCode == ReqPickOtherAudio || requestCode == ReqPickSinglePrayerAudio) && data.Data != null)
            {
                var uri = data.Data;
                try { ContentResolver?.TakePersistableUriPermission(uri, ActivityFlags.GrantReadUriPermission); } catch { }

                if (requestCode == ReqPickFajrAudio)
                {
                    AppPrefs.SetDefaultFajrAudioUri(this, uri.ToString()!);
                    AppPrefs.SetDefaultFajrSoundType(this, SoundCatalog.CustomFileIndex);
                }
                else if (requestCode == ReqPickOtherAudio)
                {
                    AppPrefs.SetDefaultOtherAudioUri(this, uri.ToString()!);
                    AppPrefs.SetDefaultOtherSoundType(this, SoundCatalog.CustomFileIndex);
                }
                else
                {
                    AppPrefs.SetPrayerCustomAudioUri(this, _pendingAudioPrayer, uri.ToString()!);
                    AppPrefs.SetPrayerSoundType(this, _pendingAudioPrayer, SoundCatalog.CustomFileIndex);
                }
                RefreshAllData();
                Toast.MakeText(this, "تم حفظ ملف الصوت بنجاح!", ToastLength.Short)!.Show();
            }
            else if (requestCode == ReqScanSetQr)
            {
                string? code = data.GetStringExtra("QR_VALUE");
                if (!string.IsNullOrEmpty(code))
                {
                    AppPrefs.SetSavedQrCode(this, code);
                    AppPrefs.SetQrChallengeEnabled(this, true);
                    RefreshAllData();
                    Toast.MakeText(this, $"تم تسجيل الرمز: {code}", ToastLength.Long)!.Show();
                }
            }
        }

        private void PreviewBuiltInModel(int modelIdx)
        {
            StopPreviewAudio();
            try
            {
                _previewPlayer = new MediaPlayer();
                var uri = SoundGenerator.TryGetBundledRawUri(this, modelIdx);
                if (uri != null)
                    _previewPlayer.SetDataSource(this, uri);
                else
                    _previewPlayer.SetDataSource(SoundGenerator.EnsureEmergencyBrutalBell(this));

                _previewPlayer.Prepare();
                if (AppPrefs.IsLoudnessBoosterEnabled(this))
                {
                    try
                    {
                        _previewBooster = new LoudnessEnhancer(_previewPlayer.AudioSessionId);
                        _previewBooster.SetTargetGain(900);
                        _previewBooster.SetEnabled(true);
                    }
                    catch { }
                }
                _previewPlayer.Start();
            }
            catch { }
        }

        private void StopPreviewAudio()
        {
            try { _previewBooster?.Release(); _previewBooster = null; } catch { }
            try { _previewPlayer?.Stop(); _previewPlayer?.Release(); _previewPlayer = null; } catch { }
        }

        private void UpdateLocationFromGps()
        {
            try
            {
                var lm = (LocationManager?)GetSystemService(LocationService);
                Location? loc = lm?.GetLastKnownLocation(LocationManager.GpsProvider)
                             ?? lm?.GetLastKnownLocation(LocationManager.NetworkProvider)
                             ?? lm?.GetLastKnownLocation(LocationManager.PassiveProvider);
                if (loc != null)
                {
                    AppPrefs.SetLatitude(this, loc.Latitude);
                    AppPrefs.SetLongitude(this, loc.Longitude);
                    AlarmScheduler.ScheduleAll(this);
                    RefreshAllData();
                    Toast.MakeText(this, "تم تحديث الإحداثيات والمواقيت والقبلة!", ToastLength.Short)!.Show();
                }
                else
                {
                    ShowManualCoordsDialog();
                }
            }
            catch
            {
                ShowManualCoordsDialog();
            }
        }

        private void ShowManualCoordsDialog()
        {
            var box = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Vertical };
            box.SetPadding(32, 20, 32, 10);
            var edtLat = new EditText(this)
            {
                Hint = "خط العرض (مثال: 15.3694)",
                Text = AppPrefs.GetLatitude(this).ToString(CultureInfo.InvariantCulture),
                InputType = Android.Text.InputTypes.ClassNumber | Android.Text.InputTypes.NumberFlagDecimal | Android.Text.InputTypes.NumberFlagSigned,
                KeyListener = Android.Text.Method.DigitsKeyListener.GetInstance("0123456789.-")
            };
            var edtLng = new EditText(this)
            {
                Hint = "خط الطول (مثال: 44.1910)",
                Text = AppPrefs.GetLongitude(this).ToString(CultureInfo.InvariantCulture),
                InputType = Android.Text.InputTypes.ClassNumber | Android.Text.InputTypes.NumberFlagDecimal | Android.Text.InputTypes.NumberFlagSigned,
                KeyListener = Android.Text.Method.DigitsKeyListener.GetInstance("0123456789.-")
            };
            box.AddView(edtLat);
            box.AddView(edtLng);

            new AlertDialog.Builder(this)
                .SetTitle("📍 تحديد الإحداثيات يدوياً")!
                .SetMessage("لم يتم العثور على موقع GPS فوري؛ أدخل خط العرض والطول يدوياً:")!
                .SetView(box)!
                .SetPositiveButton("💾 حفظ", (s, e) =>
                {
                    if (double.TryParse(edtLat.Text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double lat) &&
                        double.TryParse(edtLng.Text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double lng))
                    {
                        AppPrefs.SetLatitude(this, lat);
                        AppPrefs.SetLongitude(this, lng);
                        AlarmScheduler.ScheduleAll(this);
                        RefreshAllData();
                        Toast.MakeText(this, "تم حفظ الموقع وتحديث المواقيت!", ToastLength.Short)!.Show();
                    }
                    else
                    {
                        Toast.MakeText(this, "أدخل أرقام إحداثيات صحيحة.", ToastLength.Short)!.Show();
                    }
                })!
                .SetNegativeButton("إلغاء", (s, e) => { })!
                .Show();
        }

        private void ShowAzkarDialog()
        {
            new AlertDialog.Builder(this)
                .SetTitle("🌅 أذكار الاستيقاظ والصباح ودعاء الأذان")!
                .SetMessage(AzkarData.WakeupAndAdhanAzkar)!
                .SetPositiveButton("إغلاق", (s, e) => { })!
                .Show();
        }

        private void OpenBatterySettings()
        {
            try
            {
                if (Build.VERSION.SdkInt >= BuildVersionCodes.M)
                {
                    var i = new Intent(Settings.ActionRequestIgnoreBatteryOptimizations);
                    i.SetData(Android.Net.Uri.Parse("package:" + PackageName));
                    StartActivity(i);
                    return;
                }
            }
            catch { }

            try
            {
                var fallback = new Intent(Settings.ActionApplicationDetailsSettings);
                fallback.SetData(Android.Net.Uri.Parse("package:" + PackageName));
                StartActivity(fallback);
            }
            catch
            {
                Toast.MakeText(this, "افتح إعدادات التطبيقات ← البطارية يدوياً.", ToastLength.Short)!.Show();
            }
        }

        private void OpenExactAlarmSettings()
        {
            try
            {
                if (Build.VERSION.SdkInt >= BuildVersionCodes.S)
                {
                    var i = new Intent(Settings.ActionRequestScheduleExactAlarm);
                    i.SetData(Android.Net.Uri.Parse("package:" + PackageName));
                    StartActivity(i);
                    return;
                }
            }
            catch { }

            try
            {
                var fallback = new Intent(Settings.ActionApplicationDetailsSettings);
                fallback.SetData(Android.Net.Uri.Parse("package:" + PackageName));
                StartActivity(fallback);
            }
            catch
            {
                Toast.MakeText(this, "افتح إعدادات المنبهات الدقيقة من إعدادات النظام.", ToastLength.Short)!.Show();
            }
        }

        private void EnsureDndPolicyPermission()
        {
            if (Build.VERSION.SdkInt >= BuildVersionCodes.M)
            {
                var nm = (NotificationManager?)GetSystemService(NotificationService);
                if (nm != null && !nm.IsNotificationPolicyAccessGranted)
                {
                    try { StartActivity(new Intent(Settings.ActionNotificationPolicyAccessSettings)); } catch { }
                }
                else
                {
                    Toast.MakeText(this, "صلاحية عدم الإزعاج ممنوحة بالفعل ✅", ToastLength.Short)!.Show();
                }
            }
        }

        private LinearLayout CreateCard(string headerText)
        {
            var card = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Vertical };
            card.SetBackgroundColor(Color.ParseColor("#0E2A35"));
            card.SetPadding(26, 22, 26, 22);
            var lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
            lp.SetMargins(0, 0, 0, 22);
            card.LayoutParameters = lp;

            var header = new TextView(this) { Text = headerText, TextSize = 16 };
            header.SetTextColor(Color.ParseColor("#38BDF8"));
            header.SetTypeface(null, TypefaceStyle.Bold);
            header.SetPadding(0, 0, 0, 14);
            card.AddView(header);
            return card;
        }

        private Switch CreateSwitch(string label, bool initialState, Action<bool> onChanged)
        {
            var sw = new Switch(this) { Text = label, Checked = initialState, TextSize = 14 };
            sw.SetTextColor(Color.White);
            sw.SetPadding(0, 10, 0, 10);
            sw.CheckedChange += (s, e) => onChanged(e.IsChecked);
            return sw;
        }

        private Button CreateButton(string text, string hexColor)
        {
            var btn = new Button(this) { Text = text, TextSize = 14 };
            btn.SetAllCaps(false);
            btn.SetTextColor(Color.White);
            btn.SetBackgroundColor(Color.ParseColor(hexColor));
            var lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
            lp.SetMargins(0, 8, 0, 8);
            btn.LayoutParameters = lp;
            return btn;
        }

        private void OpenExtraAlarmsDialog()
        {
            var list = AppPrefs.GetExtraAlarms(this);
            var scroll = new ScrollView(this);
            var box = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Vertical };
            box.SetPadding(28, 20, 28, 20);

            var btnAdd = CreateButton("➕ إضافة منبه جديد", "#059669");
            btnAdd.Click += (s, e) =>
            {
                new TimePickerDialog(this, (ts, ta) =>
                {
                    list.Add(new ExtraAlarmItem
                    {
                        Label = $"منبه إضافي #{list.Count + 1}",
                        Hour = ta.HourOfDay,
                        Minute = ta.Minute,
                        Enabled = true,
                        IsIronMode = true,
                        DaysMask = 127
                    });
                    AppPrefs.SaveExtraAlarms(this, list);
                    AlarmScheduler.ScheduleAll(this);
                    Toast.MakeText(this, $"تمت إضافة المنبه ({ta.HourOfDay:D2}:{ta.Minute:D2})", ToastLength.Short)!.Show();
                    OpenExtraAlarmsDialog();
                }, 5, 30, false).Show();
            };
            box.AddView(btnAdd);

            if (list.Count == 0)
            {
                box.AddView(new TextView(this) { Text = "\nلا توجد منبهات إضافية بعد. اضغط «إضافة منبه جديد» أعلاه.", TextSize = 14 });
            }
            else
            {
                for (int i = 0; i < list.Count; i++)
                {
                    int idx = i;
                    var item = list[i];
                    var row = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Horizontal };
                    row.SetPadding(10, 14, 10, 14);

                    var sw = new Switch(this)
                    {
                        Text = $"{item.Hour:D2}:{item.Minute:D2} — {item.Label} {(item.IsIronMode ? "🔥" : "🔔")}",
                        Checked = item.Enabled,
                        LayoutParameters = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f)
                    };
                    sw.CheckedChange += (s, e) =>
                    {
                        list[idx].Enabled = e.IsChecked;
                        AppPrefs.SaveExtraAlarms(this, list);
                        AlarmScheduler.ScheduleAll(this);
                    };

                    var btnDel = new Button(this) { Text = "🗑️" };
                    btnDel.Click += (s, e) =>
                    {
                        list.RemoveAt(idx);
                        AppPrefs.SaveExtraAlarms(this, list);
                        AlarmScheduler.ScheduleAll(this);
                        OpenExtraAlarmsDialog();
                    };

                    row.AddView(sw);
                    row.AddView(btnDel);
                    box.AddView(row);
                }
            }

            scroll.AddView(box);
            new AlertDialog.Builder(this)
                .SetTitle("⏰ المنبهات الإضافية المتعددة")!
                .SetView(scroll)!
                .SetPositiveButton("تم", (s, e) => { })!
                .Show();
        }

        private void ShowExportBackupDialog()
        {
            string json = AppPrefs.ExportBackupJson(this);
            var cm = (ClipboardManager?)GetSystemService(ClipboardService);
            if (cm != null)
            {
                cm.PrimaryClip = ClipData.NewPlainText("FajrAlarmBackup", json);
            }

            var edt = new EditText(this)
            {
                Text = json,
                TextSize = 11
            };

            new AlertDialog.Builder(this)
                .SetTitle("📤 تم نسخ النسخة الاحتياطية للحافظة!")!
                .SetMessage("احتفظ بهذا النص في ملاحظاتك أو تيليجرام لاستعادته في أي وقت:")!
                .SetView(edt)!
                .SetPositiveButton("إغلاق", (s, e) => { })!
                .Show();
        }

        private void ShowImportBackupDialog()
        {
            var edt = new EditText(this)
            {
                Hint = "الصق نص النسخة الاحتياطية (JSON) هنا...",
                TextSize = 12
            };

            new AlertDialog.Builder(this)
                .SetTitle("📥 استعادة الإعدادات وسجل الالتزام")!
                .SetView(edt)!
                .SetPositiveButton("استعادة الآن", (s, e) =>
                {
                    try
                    {
                        int restored = AppPrefs.ImportBackupJson(this, edt.Text ?? "");
                        AlarmScheduler.ScheduleAll(this);
                        RefreshAllData();
                        Toast.MakeText(this, $"تمت استعادة {restored} إعداداً وسجل الالتزام بنجاح! ✅", ToastLength.Long)!.Show();
                    }
                    catch
                    {
                        Toast.MakeText(this, "صيغة النص غير صحيحة! تأكد من لصق نص JSON كاملاً.", ToastLength.Long)!.Show();
                    }
                })!
                .SetNegativeButton("إلغاء", (s, e) => { })!
                .Show();
        }
    }
}
