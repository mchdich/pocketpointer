using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PocketPointer {
    internal sealed class ControllerCode : Control {
        readonly Bitmap qr;
        public ControllerCode(Bitmap source) { qr=source; BackColor=Color.White; DoubleBuffered=true; }
        protected override void OnPaint(PaintEventArgs e) {
            int scale=Math.Max(1,Math.Min(ClientSize.Width,ClientSize.Height)/qr.Width);
            int size=scale*qr.Width;
            e.Graphics.InterpolationMode=InterpolationMode.NearestNeighbor;
            e.Graphics.PixelOffsetMode=PixelOffsetMode.Half;
            e.Graphics.DrawImage(qr,new Rectangle((ClientSize.Width-size)/2,(ClientSize.Height-size)/2,size,size),
                0,0,qr.Width,qr.Height,GraphicsUnit.Pixel);
        }
    }
    internal sealed class Window : Form {
        PhoneServer server;
        Bitmap qr;
        ControllerCode code;
        readonly Label title=new Label(),hint=new Label();
        readonly LinkLabel help=new LinkLabel();
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer {Interval=500};
        readonly KeyboardAssistant keyboard;
        bool explaining;
        static Window() { Pairing.LoadQrLibrary(); }
        public Window() {
            AutoScaleDimensions=new SizeF(96,96); AutoScaleMode=AutoScaleMode.Dpi;
            Text="Pocket Pointer"; StartPosition=FormStartPosition.CenterScreen;
            BackColor=Color.FromArgb(246,249,248); ForeColor=Color.FromArgb(23,52,47);
            Font=new Font("Segoe UI",11); FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;
            ClientSize=new Size(374,472);
            title.Bounds=new Rectangle(10,17,354,50); title.Font=new Font(Font.FontFamily,20,FontStyle.Bold);
            title.TextAlign=ContentAlignment.MiddleCenter;Controls.Add(title);
            hint.Bounds=new Rectangle(22,344,330,46); hint.TextAlign=ContentAlignment.MiddleCenter; Controls.Add(hint);
            help.Bounds=new Rectangle(22,394,330,26);help.TextAlign=ContentAlignment.MiddleCenter;
            help.LinkColor=Color.FromArgb(12,91,77);help.Text="Connection help";Controls.Add(help);
            var cert=new LinkLabel {Text="Motion certificate",TextAlign=ContentAlignment.MiddleCenter,Bounds=new Rectangle(22,430,330,25),LinkColor=help.LinkColor};
            cert.LinkClicked+=(s,e)=>{if(server!=null)MessageBox.Show(this,server.CertificateName+"\r\n\r\nSHA-256\r\n"+server.CertificateFingerprint,"This PC’s motion certificate",MessageBoxButtons.OK,MessageBoxIcon.Information);};
            Controls.Add(cert);
            keyboard=new KeyboardAssistant(message=>{hint.Text=message;});
            Shown+=(s,e)=>StartReceiver();
            help.LinkClicked+=async(s,e)=>{
                if(server==null){StartReceiver();return;}
                if(!explaining){explaining=true;hint.Text="Use the same trusted Wi-Fi. If the scan stalls, allow access below.";help.Text="Allow Wi-Fi access…";return;}
                help.Enabled=false;
                try {
                    int result=await Task.Run((Func<int>)Pairing.AllowLocalSubnet);
                    if(!IsDisposed)hint.Text=result==0 ? "Scan again with your iPhone Camera." : "Windows could not enable Wi-Fi access.";
                } catch(System.ComponentModel.Win32Exception) {if(!IsDisposed)hint.Text="Windows kept the current Wi-Fi settings.";}
                finally {if(!IsDisposed)help.Enabled=true;}
            };
            timer.Tick+=(s,e)=>{if(server!=null && server.Paired && title.Text!="Phone paired") {
                title.Text="Phone paired";if(!explaining)hint.Text="You can minimize this window.";
            }};
        }
        void StartReceiver() {
            try {
                server=new PhoneServer(PhoneServer.LanAddress(),cmd=>{
                    if(cmd.action!="pcKeyboard")return PhoneInput.Apply(cmd);
                    BeginInvoke(new Action(keyboard.Open));return null;
                });
                qr=Pairing.DrawCode(server.Url);
                code=new ControllerCode(qr){Bounds=new Rectangle(55,74,264,264),AccessibleName="Scan to connect"};
                Controls.Add(code);title.Text="Scan with iPhone";
                hint.Text="Open with iPhone Camera on the same Wi-Fi.";help.Text="Connection help";timer.Start();
            } catch(Exception ex) {
                if(server!=null){server.Dispose();server=null;}
                title.Text="Can’t connect";hint.Text=ex.Message;help.Text="Try again";
            }
        }
        protected override void Dispose(bool disposing) {
            if(disposing){timer.Dispose();if(server!=null)server.Dispose();keyboard.Dispose();if(qr!=null)qr.Dispose();}
            base.Dispose(disposing);
        }
    }
    internal static class Program {
        [STAThread] static void Main() {
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            // Opening the shortcut again raises the existing receiver.
            bool first;
            using(var instance=new Mutex(true,@"Local\PocketPointer.SingleWindow",out first)) {
                if(first) Application.Run(new Window());
                else {
                    using(var self=System.Diagnostics.Process.GetCurrentProcess())
                        foreach(var other in System.Diagnostics.Process.GetProcessesByName(self.ProcessName))
                            using(other) {
                                if(other.Id==self.Id || other.SessionId!=self.SessionId)continue;
                                var h=other.MainWindowHandle;
                                if(h!=IntPtr.Zero){if(IsIconic(h))ShowWindow(h,9);SetForegroundWindow(h);break;}
                            }
                }
            }
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h,int n);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    }
}
