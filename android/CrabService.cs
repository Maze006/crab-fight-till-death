// The crabs over other apps, as on a computer: a see-through layer that every
// touch goes straight through, and a red STOP button that ends it. Android keeps
// it going while the app is closed only as a service with a notification.
using System;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Runtime;
using Android.Views;
using ACanvas = Android.Graphics.Canvas;

namespace CrabFight.Droid
{
    [Service(Name = "io.github.maze006.crabfight.CrabService", Exported = false, ForegroundServiceType = ForegroundService.TypeSpecialUse)]
    public sealed class CrabService : Service
    {
        public static bool IsRunning;
        IWindowManager windows;
        CrabView fight;
        StopView stop;

        public override IBinder OnBind(Intent intent) { return null; }

        public override StartCommandResult OnStartCommand(Intent intent, StartCommandFlags flags, int startId)
        {
            if (intent != null && intent.Action == "stop")
            {
                StopSelf();
                return StartCommandResult.NotSticky;
            }
            Arena.Open(this);
            StartAsForeground();
            if (fight == null) ShowCrabs();
            return StartCommandResult.NotSticky;
        }

        void StartAsForeground()
        {
            var manager = (NotificationManager)GetSystemService(NotificationService);
            manager.CreateNotificationChannel(new NotificationChannel("crabs", "Crabs over other apps", NotificationImportance.Low));
            var home = PendingIntent.GetActivity(this, 1, new Intent(this, typeof(MainActivity)), PendingIntentFlags.Immutable);
            var end = PendingIntent.GetService(this, 2, new Intent(this, typeof(CrabService)).SetAction("stop"), PendingIntentFlags.Immutable);
            Notification note = new Notification.Builder(this, "crabs")
                .SetSmallIcon(Resource.Drawable.notify)
                .SetContentTitle("The crabs are fighting over your apps")
                .SetContentText("Tap to bring them back into Crab Fight.")
                .SetContentIntent(home)
                .AddAction(new Notification.Action.Builder(Android.Graphics.Drawables.Icon.CreateWithResource(this, Resource.Drawable.notify), "Stop", end).Build())
                .SetOngoing(true)
                .Build();
            if (OperatingSystem.IsAndroidVersionAtLeast(34)) StartForeground(1, note, ForegroundService.TypeSpecialUse);
            else StartForeground(1, note);
        }

        void ShowCrabs()
        {
            windows = GetSystemService(WindowService).JavaCast<IWindowManager>();
            float d = Resources.DisplayMetrics.Density;
            fight = new CrabView(this, "overlay");
            var whole = new WindowManagerLayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent,
                WindowManagerTypes.ApplicationOverlay,
                WindowManagerFlags.NotFocusable | WindowManagerFlags.NotTouchable | WindowManagerFlags.LayoutInScreen | WindowManagerFlags.HardwareAccelerated,
                Format.Translucent);
            // Android lets touches through to the apps below only while a layer like this is at most 80% opaque.
            whole.Alpha = 0.8f;
            if (OperatingSystem.IsAndroidVersionAtLeast(28)) whole.LayoutInDisplayCutoutMode = LayoutInDisplayCutoutMode.ShortEdges;
            if (OperatingSystem.IsAndroidVersionAtLeast(30)) whole.FitInsetsTypes = 0;
            windows.AddView(fight, whole);

            stop = new StopView(this, () => StopSelf());
            var corner = new WindowManagerLayoutParams((int)(96 * d), (int)(36 * d), WindowManagerTypes.ApplicationOverlay,
                WindowManagerFlags.NotFocusable | WindowManagerFlags.LayoutInScreen | WindowManagerFlags.HardwareAccelerated, Format.Translucent);
            corner.Gravity = GravityFlags.Top | GravityFlags.End;
            corner.X = (int)(14 * d);
            corner.Y = (int)(40 * d);
            windows.AddView(stop, corner);
            IsRunning = true;
        }

        public override void OnDestroy()
        {
            IsRunning = false;
            if (fight != null)
            {
                windows.RemoveView(fight);
                windows.RemoveView(stop);
                fight = null;
            }
            Arena.Save();
            base.OnDestroy();
        }
    }

    // The red STOP button, as on Windows and Mac.
    public sealed class StopView : View
    {
        readonly Action stop;
        readonly Paint fill = new Paint(PaintFlags.AntiAlias), edge = new Paint(PaintFlags.AntiAlias), words = new Paint(PaintFlags.AntiAlias);
        readonly float d;
        bool isHot;

        public StopView(Context context, Action stop) : base(context)
        {
            this.stop = stop;
            d = context.Resources.DisplayMetrics.Density;
            edge.SetStyle(Paint.Style.Stroke);
            edge.StrokeWidth = 2 * d;
            edge.Color = Color.White;
            words.Color = Color.White;
            words.TextSize = 14 * d;
            words.SetTypeface(Typeface.DefaultBold);
            ContentDescription = "Stop Crab Fight";
        }

        protected override void OnDraw(ACanvas canvas)
        {
            float w = Width, h = Height, r = 8 * d;
            fill.Color = isHot ? Color.Rgb(240, 61, 51) : Color.Rgb(209, 33, 33);
            canvas.DrawRoundRect(d, d, w - d, h - d, r, r, fill);
            canvas.DrawRoundRect(d, d, w - d, h - d, r, r, edge);
            float side = h / 3;
            canvas.DrawRect(side, side, 2 * side, 2 * side, words);
            canvas.DrawText("STOP", side * 2 + 9 * d, h / 2 - (words.Descent() + words.Ascent()) / 2, words);
        }

        public override bool OnTouchEvent(MotionEvent e)
        {
            switch (e.Action)
            {
                case MotionEventActions.Down:
                    isHot = true;
                    break;
                case MotionEventActions.Cancel:
                    isHot = false;
                    break;
                case MotionEventActions.Up:
                    isHot = false;
                    if (e.GetX() >= 0 && e.GetX() <= Width && e.GetY() >= 0 && e.GetY() <= Height) stop();
                    break;
            }
            Invalidate();
            return true;
        }
    }
}
