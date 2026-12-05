using System;
using Android.Content;
using Android.Graphics;
using Android.Views;

namespace FajrIronAlarm.Views
{
    public class QiblaCompassView : View
    {
        private float _azimuthDeg = 0f;
        private float _qiblaBearingDeg = 326f;

        private readonly Paint _ringPaint = new Paint(PaintFlags.AntiAlias);
        private readonly Paint _bgPaint = new Paint(PaintFlags.AntiAlias);
        private readonly Paint _textPaint = new Paint(PaintFlags.AntiAlias);
        private readonly Paint _qiblaPaint = new Paint(PaintFlags.AntiAlias);
        private readonly Paint _northPaint = new Paint(PaintFlags.AntiAlias);

        public QiblaCompassView(Context context) : base(context)
        {
            _bgPaint.Color = Color.ParseColor("#0B2933");
            _bgPaint.SetStyle(Paint.Style.Fill);

            _ringPaint.Color = Color.ParseColor("#38BDF8");
            _ringPaint.SetStyle(Paint.Style.Stroke);
            _ringPaint.StrokeWidth = 6f;

            _textPaint.Color = Color.White;
            _textPaint.TextSize = 36f;
            _textPaint.TextAlign = Paint.Align.Center;
            _textPaint.SetTypeface(Typeface.DefaultBold);

            _qiblaPaint.Color = Color.ParseColor("#F59E0B");
            _qiblaPaint.SetStyle(Paint.Style.Fill);

            _northPaint.Color = Color.ParseColor("#EF4444");
            _northPaint.SetStyle(Paint.Style.Fill);
        }

        public void UpdateAngles(float azimuthDeg, float qiblaBearingDeg)
        {
            _azimuthDeg = azimuthDeg;
            _qiblaBearingDeg = qiblaBearingDeg;
            Invalidate();
        }

        protected override void OnDraw(Canvas canvas)
        {
            base.OnDraw(canvas);
            float cx = Width / 2f;
            float cy = Height / 2f;
            float radius = Math.Min(cx, cy) * 0.84f;

            float delta = Math.Abs(((_qiblaBearingDeg - _azimuthDeg + 540f) % 360f) - 180f);
            bool aligned = delta <= 6f;

            _ringPaint.Color = aligned ? Color.ParseColor("#10B981") : Color.ParseColor("#38BDF8");
            _ringPaint.StrokeWidth = aligned ? 12f : 6f;

            canvas.DrawCircle(cx, cy, radius, _bgPaint);
            canvas.DrawCircle(cx, cy, radius, _ringPaint);

            canvas.Save();
            canvas.Rotate(-_azimuthDeg, cx, cy);

            DrawCardinal(canvas, "ش", cx, cy - radius + 48f, Color.ParseColor("#EF4444"));
            DrawCardinal(canvas, "ج", cx, cy + radius - 22f, Color.LightGray);
            DrawCardinal(canvas, "ق", cx + radius - 34f, cy + 12f, Color.LightGray);
            DrawCardinal(canvas, "غ", cx - radius + 34f, cy + 12f, Color.LightGray);

            var northPath = new Android.Graphics.Path();
            northPath.MoveTo(cx, cy - radius * 0.72f);
            northPath.LineTo(cx - 12f, cy - radius * 0.56f);
            northPath.LineTo(cx + 12f, cy - radius * 0.56f);
            northPath.Close();
            canvas.DrawPath(northPath, _northPaint);

            canvas.Save();
            canvas.Rotate(_qiblaBearingDeg, cx, cy);
            _qiblaPaint.Color = aligned ? Color.ParseColor("#10B981") : Color.ParseColor("#F59E0B");

            var qiblaPath = new Android.Graphics.Path();
            qiblaPath.MoveTo(cx, cy - radius * 0.86f);
            qiblaPath.LineTo(cx - 28f, cy + radius * 0.12f);
            qiblaPath.LineTo(cx, cy - radius * 0.06f);
            qiblaPath.LineTo(cx + 28f, cy + radius * 0.12f);
            qiblaPath.Close();
            canvas.DrawPath(qiblaPath, _qiblaPaint);

            var kaabaPaint = new Paint(PaintFlags.AntiAlias) { Color = Color.Black };
            canvas.DrawRect(cx - 14f, cy - radius * 0.62f, cx + 14f, cy - radius * 0.46f, kaabaPaint);
            var goldLine = new Paint(PaintFlags.AntiAlias) { Color = Color.ParseColor("#FBBF24"), StrokeWidth = 4f };
            canvas.DrawLine(cx - 14f, cy - radius * 0.57f, cx + 14f, cy - radius * 0.57f, goldLine);

            canvas.Restore();
            canvas.Restore();

            var centerPaint = new Paint(PaintFlags.AntiAlias) { Color = Color.White };
            canvas.DrawCircle(cx, cy, 12f, centerPaint);
        }

        private void DrawCardinal(Canvas c, string label, float x, float y, Color color)
        {
            _textPaint.Color = color;
            c.DrawText(label, x, y, _textPaint);
        }
    }
}
