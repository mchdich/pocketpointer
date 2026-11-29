using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PocketPointer {
    internal sealed class LiveTyping {
        [StructLayout(LayoutKind.Sequential)]
        struct GuiInfo {
            public int size,flags;
            public IntPtr active,focus,capture,menu,move,caret;
            public int left,top,right,bottom;
        }
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread,ref GuiInfo info);
        string session;
        IntPtr window,focus;
        public string Apply(PhoneCommand cmd) {
            var current=GetForegroundWindow();
            uint pid;uint thread=GetWindowThreadProcessId(current,out pid);
            var info=new GuiInfo{size=Marshal.SizeOf(typeof(GuiInfo))};
            using(var self=Process.GetCurrentProcess()) {
                if(current==IntPtr.Zero || thread==0 || pid==self.Id || !GetGUIThreadInfo(thread,ref info))
                    return "Select a Windows text field to type.";
            }
            if(cmd.action=="beginTyping") {
                if(String.IsNullOrEmpty(cmd.editor) || cmd.editor.Length>80)return "Invalid keyboard session.";
                session=cmd.editor;window=current;focus=info.focus;return null;
            }
            if(session==null || session!=cmd.editor || window!=current || focus!=info.focus)
                return "The Windows field changed. Tap it to continue typing.";
            if(cmd.action=="liveKey") {
                switch(cmd.key) {
                    case "enter": Typing.Key(13);break;
                    case "backspace": Typing.Key(8);break;
                    case "delete": Typing.Key(46,true);break;
                    default:return "Unknown editing key.";
                }
            } else {
                if(cmd.back<0 || cmd.remove<0 || cmd.back+ (long)cmd.remove>2048 || cmd.text==null || cmd.text.Length>2048)
                    return "Text edit is too large.";
                Typing.Edit(cmd.back,cmd.remove,cmd.text);
            }
            return null;
        }
    }
}
