// Shows the fight: each frame of the screen, moves it on and draws what changed.
using System;
using Android.Content;
using Android.Graphics;
using Android.Util;
using Android.Views;
using ACanvas = Android.Graphics.Canvas;

namespace CrabFight.Droid
{
    public sealed class CrabView : View, Choreographer.IFrameCallback
    {
        readonly string name;
        readonly Paint paint;
        readonly Rect whole = new Rect();
        Bitmap bitmap;
        int bitmapShrink = 1;
        long lastNanos;
        bool isRunning;
        double sinceLook, sinceLog;
        public int Frames;

        public CrabView(Context context, string name) : base(context)
        {
            this.name = name;
            // The fight paints blue, green, red, alpha in memory; a bitmap reads red, green, blue, alpha.
            paint = new Paint { FilterBitmap = false };
            paint.SetColorFilter(new ColorMatrixColorFilter(new float[]
            {
                0, 0, 1, 0, 0,
                0, 1, 0, 0, 0,
                1, 0, 0, 0, 0,
                0, 0, 0, 1, 0,
            }));
            ContentDescription = "Two pixel crabs fighting";
        }

        // Holds the fight from now on, at this view's size.
        public void Take()
        {
            Arena.Take(this);
            if (Width > 0 && Height > 0) Arena.Fit(this, Width, Height);
        }

        protected override void OnAttachedToWindow()
        {
            base.OnAttachedToWindow();
            Arena.Take(this);
            isRunning = true;
            lastNanos = 0;
            Choreographer.Instance.PostFrameCallback(this);
        }

        protected override void OnDetachedFromWindow()
        {
            isRunning = false;
            Arena.Let(this);
            base.OnDetachedFromWindow();
        }

        protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
        {
            base.OnSizeChanged(w, h, oldw, oldh);
            if (Arena.Holder == this) Arena.Fit(this, w, h);
        }

        public void DoFrame(long nanos)
        {
            if (!isRunning) return;
            Choreographer.Instance.PostFrameCallback(this);
            double seconds = lastNanos == 0 ? 0 : (nanos - lastNanos) / 1e9;
            lastNanos = nanos;
            sinceLook += seconds;
            sinceLog += seconds;
            try
            {
                if (sinceLook > 0.5)
                {
                    sinceLook = 0;
                    Arena.Look(Context);
                }
                if (sinceLog > 5)
                {
                    sinceLog = 0;
                    Log.Info("CrabFight", name + " frames=" + Frames + " picture=" + Arena.Wide + "x" + Arena.Tall + " holds=" + (Arena.Holder == this));
                }
                if (Arena.Holder != null && Arena.Holder != this) return;
                Arena.Fit(this, Width, Height);
                if (Arena.Holder != this) return;
                if (bitmap == null || bitmap.Width != Arena.Wide || bitmap.Height != Arena.Tall)
                {
                    bitmap = Bitmap.CreateBitmap(Arena.Wide, Arena.Tall, Bitmap.Config.Argb8888);
                    bitmapShrink = Arena.Shrink;
                }
                if (Arena.Frame(this, seconds, bitmap))
                {
                    Frames++;
                    Invalidate();
                }
            }
            catch (Exception e)
            {
                Log.Error("CrabFight", e.ToString());
            }
        }

        protected override void OnDraw(ACanvas canvas)
        {
            base.OnDraw(canvas);
            if (bitmap == null || Arena.Holder != this) return;
            whole.Set(0, 0, bitmap.Width * bitmapShrink, bitmap.Height * bitmapShrink);
            canvas.DrawBitmap(bitmap, null, whole, paint);
        }
    }
}
