using System;
using System.Collections.Generic;
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Hardware.Camera2;
using Android.OS;
using Android.Views;
using Android.Widget;

namespace FajrIronAlarm
{
    [Activity(
        Name = "com.yasser.fajrironalarm.QrScannerActivity",
        Label = "مسح رمز التحقق QR",
        Exported = false,
        ScreenOrientation = Android.Content.PM.ScreenOrientation.Portrait)]
    public class QrScannerActivity : Activity, TextureView.ISurfaceTextureListener
    {
        private TextureView _textureView = null!;
        private CameraDevice? _cameraDevice;
        private CameraCaptureSession? _captureSession;
        private string _mode = "VERIFY";

        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            _mode = Intent?.GetStringExtra("MODE") ?? "VERIFY";

            var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
            root.SetBackgroundColor(Color.Black);
            root.SetPadding(24, 32, 24, 32);

            var title = new TextView(this)
            {
                Text = _mode == "REGISTER"
                    ? "وجّه الكاميرا نحو رمز QR أو أدخل الرمز السري المطبوع"
                    : "وجّه الكاميرا نحو بطاقة QR ثم أدخل الرمز لإثبات الاستيقاظ",
                TextSize = 16,
                Gravity = GravityFlags.Center
            };
            title.SetTextColor(Color.White);
            title.SetPadding(0, 0, 0, 16);
            root.AddView(title);

            _textureView = new TextureView(this);
            _textureView.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 720);
            _textureView.SurfaceTextureListener = this;
            root.AddView(_textureView);

            var hint = new TextView(this)
            {
                Text = "أدخل الرمز المكتوب أسفل بطاقة QR الخاصة بك:",
                TextSize = 13,
                Gravity = GravityFlags.Center
            };
            hint.SetTextColor(Color.LightGray);
            hint.SetPadding(0, 18, 0, 8);
            root.AddView(hint);

            var edtCode = new EditText(this)
            {
                Hint = _mode == "REGISTER" ? "مثال: FAJR_WUDU_01" : "أدخل الرمز المسجّل...",
                TextSize = 18,
                Gravity = GravityFlags.Center
            };
            edtCode.SetTextColor(Color.White);
            edtCode.SetHintTextColor(Color.Gray);
            root.AddView(edtCode);

            var btnConfirm = new Button(this)
            {
                Text = _mode == "REGISTER" ? "💾 حفظ رمز التحقق" : "✅ تأكيد الرمز",
                TextSize = 16
            };
            btnConfirm.SetBackgroundColor(Color.ParseColor("#059669"));
            btnConfirm.SetTextColor(Color.White);
            btnConfirm.Click += (s, e) =>
            {
                string val = edtCode.Text?.Trim() ?? "";
                if (string.IsNullOrEmpty(val))
                {
                    Toast.MakeText(this, "يرجى إدخال الرمز أولاً", ToastLength.Short)!.Show();
                    return;
                }
                var res = new Intent();
                res.PutExtra("QR_VALUE", val);
                SetResult(Result.Ok, res);
                Finish();
            };
            root.AddView(btnConfirm);

            SetContentView(root);
        }

        public void OnSurfaceTextureAvailable(SurfaceTexture surface, int width, int height) => OpenBackCamera(surface);
        public bool OnSurfaceTextureDestroyed(SurfaceTexture surface) { CloseCamera(); return true; }
        public void OnSurfaceTextureSizeChanged(SurfaceTexture surface, int width, int height) { }
        public void OnSurfaceTextureUpdated(SurfaceTexture surface) { }

        private void OpenBackCamera(SurfaceTexture surfaceTexture)
        {
            try
            {
                var manager = (CameraManager?)GetSystemService(CameraService);
                if (manager == null) return;

                string? backCamId = null;
                foreach (var id in manager.GetCameraIdList())
                {
                    var chars = manager.GetCameraCharacteristics(id);
                    var facing = (int?)chars.Get(CameraCharacteristics.LensFacing);
                    if (facing == (int)LensFacing.Back) { backCamId = id; break; }
                }
                if (backCamId == null) return;

                manager.OpenCamera(backCamId, new CamStateCallback(cam =>
                {
                    _cameraDevice = cam;
                    surfaceTexture.SetDefaultBufferSize(1280, 720);
                    var surface = new Surface(surfaceTexture);
                    var builder = _cameraDevice.CreateCaptureRequest(CameraTemplate.Preview);
                    builder.AddTarget(surface);

#pragma warning disable CS0618
                    _cameraDevice.CreateCaptureSession(new List<Surface> { surface },
                        new SessionCallback(session =>
                        {
                            _captureSession = session;
                            _captureSession.SetRepeatingRequest(builder.Build(), null, null);
                        }), null);
#pragma warning restore CS0618
                }), null);
            }
            catch { }
        }

        private void CloseCamera()
        {
            try { _captureSession?.Close(); } catch { }
            try { _cameraDevice?.Close(); } catch { }
        }

        private class CamStateCallback : CameraDevice.StateCallback
        {
            private readonly Action<CameraDevice> _onOpened;
            public CamStateCallback(Action<CameraDevice> onOpened) => _onOpened = onOpened;
            public override void OnOpened(CameraDevice camera) => _onOpened(camera);
            public override void OnDisconnected(CameraDevice camera) => camera.Close();
            public override void OnError(CameraDevice camera, CameraError error) => camera.Close();
        }

        private class SessionCallback : CameraCaptureSession.StateCallback
        {
            private readonly Action<CameraCaptureSession> _onConfigured;
            public SessionCallback(Action<CameraCaptureSession> onConfigured) => _onConfigured = onConfigured;
            public override void OnConfigured(CameraCaptureSession session) => _onConfigured(session);
            public override void OnConfigureFailed(CameraCaptureSession session) { }
        }
    }
}
