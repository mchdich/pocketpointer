using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PocketPointer {
    // WM_MOUSEACTIVATE is answered before Windows can move focus away from the target field.
    internal sealed class KeyWindow : Form {
        sealed class Cap {
            public string normal, shifted;
            public Rectangle box;
        }
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr handle,int command);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr handle);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
        public bool IsDisplayed { get { return IsHandleCreated && IsWindowVisible(Handle); } }
        readonly List<Cap> caps=new List<Cap>();
        readonly Action<string> report;
        readonly Font keyFont=new Font("Segoe UI",12,FontStyle.Regular);
        bool shift;
        public KeyWindow(Action<string> report) {
            this.report=report;
            Text="Pocket Pointer keyboard"; FormBorderStyle=FormBorderStyle.None;
            ShowInTaskbar=false; TopMost=true; StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.None; DoubleBuffered=true;
            BackColor=Color.FromArgb(29,46,53); AccessibleName=Text;
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams {
            get { var p=base.CreateParams; p.ExStyle|=0x08000000 | 0x80; return p; }
        }
        protected override void WndProc(ref Message m) {
            if (m.Msg==0x21) { m.Result=(IntPtr)3; return; } // MA_NOACTIVATE
            if (m.Msg==0x201 || m.Msg==0x203) { m.Result=IntPtr.Zero; return; }
            if (m.Msg==0x202) {
                long xy=m.LParam.ToInt64();
                Press(new Point((short)(xy & 65535),(short)((xy >> 16) & 65535)));
                m.Result=IntPtr.Zero; return;
            }
            base.WndProc(ref m);
        }
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr handle);
        public void OpenAt(Point cursor) {
            var original=GetForegroundWindow();
            var area=Screen.FromPoint(cursor).WorkingArea;
            int width=Math.Min(area.Width-16,Math.Max(660,(int)(area.Width*.68)));
            int height=Math.Min(area.Height/2,Math.Max(220,(int)(width*.29)));
            bool above=cursor.Y>area.Top+area.Height/2;
            Bounds=new Rectangle(area.Left+(area.Width-width)/2,above ? area.Top+6 : area.Bottom-height-6,width,height);
            shift=false; LayoutCaps();
            // Showing a Form normally can activate it when the target field shares a UI thread.
            SetWindowPos(Handle,new IntPtr(-1),Left,Top,Width,Height,0x0010 | 0x0040);
            if (original!=IntPtr.Zero && GetForegroundWindow()==Handle) SetForegroundWindow(original);
            Invalidate();
        }
        void LayoutCaps() {
            caps.Clear();
            AddRow(0,"1234567890-=","!@#$%^&*()_+","Backspace");
            AddRow(1,"qwertyuiop[]\\","QWERTYUIOP{}|",null);
            AddRow(2,"asdfghjkl;'","ASDFGHJKL:\"","Enter");
            AddRow(3,"zxcvbnm,./","ZXCVBNM<>?","Shift");
            AddRow(4,"`","~","Tab|Space|Left|Right|Done");
        }
        void AddRow(int row,string regular,string shifted,string special) {
            var labels=new List<string>();
            foreach(char c in regular) labels.Add(c.ToString());
            if (special!=null) labels.AddRange(special.Split('|'));
            float total=0;
            foreach(string label in labels) total+=Weight(label);
            int h=(ClientSize.Height-12)/5;
            float left=6;
            for(int i=0;i<labels.Count;++i) {
                float right=left+(ClientSize.Width-12)*Weight(labels[i])/total;
                caps.Add(new Cap {normal=labels[i], shifted=i<shifted.Length ? shifted[i].ToString() : labels[i],
                    box=new Rectangle((int)left+2,7+row*h,(int)right-(int)left-4,h-4)});
                left=right;
            }
        }
        static float Weight(string label) {
            if (label=="Space") return 6;
            return label.Length==1 ? 1 : 1.7f;
        }
        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            using(var special=new SolidBrush(Color.FromArgb(188,211,211)))
            using(var active=new SolidBrush(Color.FromArgb(108,211,186))) {
                foreach(var k in caps) {
                    bool highlighted=k.normal=="Done" || (k.normal=="Shift" && shift);
                    e.Graphics.FillRectangle(highlighted ? active : k.normal.Length>1 ? special : Brushes.WhiteSmoke,k.box);
                    TextRenderer.DrawText(e.Graphics,shift ? k.shifted : k.normal,keyFont,k.box,Color.FromArgb(15,34,43),
                        TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix);
                }
            }
        }
        void Press(Point location) {
            var cap=caps.Find(k=>k.box.Contains(location));
            if (cap==null) return;
            string key=shift ? cap.shifted : cap.normal;
            if (key=="Done") { ShowWindow(Handle,0); return; }
            if (key=="Shift") { shift=!shift; Invalidate(); return; }
            try {
                switch(key) {
                    case "Backspace": Typing.Key(8); break;
                    case "Tab": Typing.Key(9); break;
                    case "Enter": Typing.Key(13); break;
                    case "Left": Typing.Key(37,true); break;
                    case "Right": Typing.Key(39,true); break;
                    case "Space": Typing.Text(" "); break;
                    default: Typing.Text(key); break;
                }
            } catch (InvalidOperationException ex) { report(ex.Message); }
            if (shift && (key.Length==1 || key=="Space")) { shift=false; Invalidate(); }
        }
        protected override void Dispose(bool disposing) {
            if (disposing) keyFont.Dispose();
            base.Dispose(disposing);
        }
    }
}
