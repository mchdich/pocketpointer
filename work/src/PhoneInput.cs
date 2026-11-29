using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PocketPointer {
    public sealed class PhoneCommand {
        public string action {get;set;}
        public string text {get;set;}
        public string id {get;set;}
        public long seq {get;set;}
        public double? horizontal {get;set;}
        public double? vertical {get;set;}
        public string editor {get;set;}
        public string key {get;set;}
        public int back {get;set;}
        public int remove {get;set;}
        public int dx {get;set;}
        public int dy {get;set;}
    }
    internal static class PhoneInput {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int process);
        internal static string Apply(PhoneCommand cmd) {
            var mouse=new DesktopMouse();
            switch(cmd.action) {
                case "aim":
                    if(!cmd.horizontal.HasValue || !cmd.vertical.HasValue ||
                        !(Math.Abs(cmd.horizontal.Value)<=180 && Math.Abs(cmd.vertical.Value)<=180))
                        return "Invalid aim reading.";
                    var screen=Screen.PrimaryScreen.Bounds;
                    double pixelsPerDegree=(screen.Width-1)/46.0;
                    int aimedX=screen.Left+(int)Math.Round((screen.Width-1)*0.5+cmd.horizontal.Value*pixelsPerDegree);
                    int aimedY=screen.Top+(int)Math.Round((screen.Height-1)*0.5-cmd.vertical.Value*pixelsPerDegree);
                    mouse.Move(new Point(Clamp(aimedX,screen.Left,screen.Right-1),Clamp(aimedY,screen.Top,screen.Bottom-1)));
                    return null;
                case "move":
                    var current=Cursor.Position;
                    var bounds=SystemInformation.VirtualScreen;
                    int x=current.X+Clamp(cmd.dx,-1200,1200), y=current.Y+Clamp(cmd.dy,-1200,1200);
                    mouse.Move(new Point(Clamp(x,bounds.Left,bounds.Right-1),Clamp(y,bounds.Top,bounds.Bottom-1)));
                    return null;
                case "click": mouse.Click(false,false);return null;
                case "right": mouse.Click(true,false);return null;
                case "wheel":
                    if(Math.Abs((long)cmd.dy)>100)return "Invalid scroll distance.";
                    if(cmd.dy!=0)mouse.Scroll(cmd.dy);
                    return null;
                case "up": mouse.Scroll(1);return null;
                case "down": mouse.Scroll(-1);return null;
            }
            int process;
            using(var self=Process.GetCurrentProcess()) {
                if(GetWindowThreadProcessId(GetForegroundWindow(),out process)==0 || process==self.Id)
                    return "Select a text field in another Windows app first.";
            }
            switch(cmd.action) {
                case "text":
                    if(String.IsNullOrEmpty(cmd.text) || cmd.text.Length>2048) return "Send between 1 and 2,048 characters at a time.";
                    Typing.Text(cmd.text);return null;
                case "enter": Typing.Key(13);return null;
                case "tab": Typing.Key(9);return null;
                case "backspace": Typing.Key(8);return null;
                default: return "Unknown control.";
            }
        }
        static int Clamp(int value,int min,int max) { return Math.Max(min,Math.Min(value,max)); }
    }
}
