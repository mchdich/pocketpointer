using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

namespace PocketPointer {
    public sealed class Channel { public double?[] buffer { get; set; } }
    public sealed class PhoneStatus {
        public string session { get; set; }
        public bool measuring { get; set; }
    }
    public sealed class Frame {
        public Dictionary<string, Channel> buffer { get; set; }
        public PhoneStatus status { get; set; }
        public double Value(string name) {
            Channel c;
            if (!buffer.TryGetValue(name, out c) || c == null || c.buffer == null)
                throw new InvalidDataException("Open Pocket Pointer on the phone and reconnect.");
            return c.buffer.Length == 0 ? double.NaN : c.buffer[c.buffer.Length - 1] ?? double.NaN;
        }
    }
    internal interface IMouse {
        void Move(Point point);
        void Click(bool right, bool twice);
        void Scroll(int detents);
    }
    internal sealed class DesktopMouse : IMouse {
        [StructLayout(LayoutKind.Sequential)]
        struct MouseInput { public int x, y; public uint data, flags, time; public UIntPtr extra; }
        [StructLayout(LayoutKind.Sequential)]
        struct Input { public uint type; public MouseInput mouse; }
        [DllImport("user32.dll", SetLastError=true)]
        static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll", SetLastError=true)]
        static extern uint SendInput(uint count, Input[] inputs, int size);
        public void Move(Point p) {
            if (!SetCursorPos(p.X, p.Y)) throw new Win32Exception();
        }
        public void Scroll(int detents) {
            var items = new Input[1];
            items[0].mouse.flags = 0x0800;  // MOUSEEVENTF_WHEEL
            items[0].mouse.data = unchecked((uint)(120 * detents));
            Send(items);
        }
        public void Click(bool right, bool twice) {
            var items = new Input[twice ? 4 : 2];
            for (int i = 0; i < items.Length; ++i)
                items[i].mouse.flags = (i % 2 == 0) ? (right ? 8u : 2u) : (right ? 16u : 4u);
            Send(items);
        }
        static void Send(Input[] items) {
            if (SendInput((uint)items.Length, items, Marshal.SizeOf(typeof(Input))) != items.Length)
                throw new InvalidOperationException("Windows blocked pointer input. Switch to an ordinary desktop window and reconnect.");
        }
    }
    internal sealed class Pointer {
        internal const string Query = "get?qw=full&qx=full&qy=full&qz=full&sample=full&center=full&left=full&right=full&twice=full&scrollUp=full&scrollDown=full&keyboard=full";
        readonly Rectangle bounds;
        readonly IMouse mouse;
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 32768 };
        static readonly string[] buttons = { "center", "left", "right", "twice", "scrollUp", "scrollDown", "keyboard" };
        public event Action ClickedFieldCandidate;
        public event Action KeyboardRequested;
        readonly double[] lastButtons = new double[buttons.Length];
        double centerYaw, centerPitch, px, py, lastSample = double.NaN;
        string session;
        bool calibrated;
        public Pointer(Rectangle screen, IMouse mouse) { bounds = screen; this.mouse = mouse; }
        public string Update(string data, int sensitivity) {
            return Update(json.Deserialize<Frame>(data),sensitivity,false);
        }
        public string Update(Frame f,int sensitivity,bool autoCenter) {
            if (f == null || f.status == null || f.buffer == null || String.IsNullOrEmpty(f.status.session))
                throw new InvalidDataException("This address did not return a phyphox session.");
            double t = f.Value("sample");
            double w=f.Value("qw"), x=f.Value("qx"), y=f.Value("qy"), z=f.Value("qz");
            var stamps = new double[buttons.Length];
            for (int i=0; i<buttons.Length; ++i) {
                // The original phone profile only has the first four actions.
                stamps[i] = i>=4 && !f.buffer.ContainsKey(buttons[i]) ? double.NaN : f.Value(buttons[i]);
            }
            double norm = w*w+x*x+y*y+z*z;
            if (!f.status.measuring || double.IsNaN(t) || !(norm > 0.5 && norm < 1.5)) {
                lastSample = double.NaN;
                calibrated = false;
                return f.status.measuring ? "Waiting for motion data from the iPhone…" : "Tap Play in Pocket Pointer on your iPhone.";
            }
            double dt = t - lastSample;
            bool reset = session != f.status.session || double.IsNaN(dt) || dt < 0 || dt > 0.65;
            session = f.status.session;
            lastSample = t;
            var pressed = new bool[buttons.Length];
            for (int i=0; i<buttons.Length; ++i) {
                pressed[i] = !reset && !double.IsNaN(stamps[i]) && stamps[i] != lastButtons[i]
                    && stamps[i] >= t - 0.65 && stamps[i] <= t + 0.05;
                lastButtons[i] = stamps[i];
            }
            if (reset) calibrated = false;

            // The second column of the quaternion rotation matrix is the phone's top-edge direction.
            double east = 2*(x*y-w*z)/norm, north = 1-2*(x*x+z*z)/norm, up = 2*(y*z+w*x)/norm;
            double yaw = Math.Atan2(east, north);
            double pitch = Math.Atan2(up, Math.Sqrt(east*east+north*north));
            if (autoCenter && !calibrated && Math.Abs(up)<=0.95) pressed[0]=true;
            if (pressed[0]) {
                if (Math.Abs(up) > 0.95) {
                    calibrated = false;
                    return "Lower the top edge toward the screen and tap Recenter.";
                }
                centerYaw=yaw; centerPitch=pitch; calibrated=true;
                px=bounds.Left+(bounds.Width-1)*0.5; py=bounds.Top+(bounds.Height-1)*0.5;
            }
            if (!calibrated) return "Aim at the middle of the display and tap Recenter on the phone.";

            // Wrapping keeps a sweep across north continuous. Equal angle changes have equal pixel gain.
            double radians = Math.Atan2(Math.Sin(yaw-centerYaw), Math.Cos(yaw-centerYaw));
            double gain = bounds.Width / (2.0 * (38.0 - 3.0*sensitivity) * Math.PI/180.0);
            double targetX = Math.Max(bounds.Left, Math.Min(bounds.Right-1, bounds.Left+(bounds.Width-1)*0.5+radians*gain));
            double targetY = Math.Max(bounds.Top, Math.Min(bounds.Bottom-1, bounds.Top+(bounds.Height-1)*0.5-(pitch-centerPitch)*gain));
            if (dt > 0 || pressed[0]) {
                double blend = pressed[0] ? 1 : 1-Math.Exp(-dt/0.025);
                px+=(targetX-px)*blend; py+=(targetY-py)*blend;
                mouse.Move(new Point((int)Math.Round(px), (int)Math.Round(py)));
            }
            if (pressed[1]) mouse.Click(false, false);
            if (pressed[2]) mouse.Click(true, false);
            if (pressed[3]) mouse.Click(false, true);
            if (pressed[1] || pressed[3]) {
                var clicked=ClickedFieldCandidate;
                if (clicked!=null) clicked();
            }
            if (pressed[4]) mouse.Scroll(1);
            if (pressed[5]) mouse.Scroll(-1);
            if (pressed[6]) {
                var open=KeyboardRequested;
                if (open!=null) open();
            }
            return "Connected  ·  Aim to move. Tap the phone controls to click or scroll.";
        }
    }
}
