using System;
using System.Runtime.InteropServices;
namespace PocketPointer {
    internal static class Typing {
        [StructLayout(LayoutKind.Sequential)]
        struct KeyInput { public ushort virtualKey, scan; public uint flags,time; public UIntPtr extra; }
        [StructLayout(LayoutKind.Sequential)]
        struct MouseSize { public int x,y; public uint data,flags,time; public UIntPtr extra; }
        [StructLayout(LayoutKind.Explicit)]
        struct InputUnion {
            [FieldOffset(0)] public KeyInput key;
            [FieldOffset(0)] public MouseSize mouse;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Input { public uint type; public InputUnion value; }
        [DllImport("user32.dll",SetLastError=true)]
        static extern uint SendInput(uint count,Input[] input,int size);
        internal static void Text(string text) {
            string clean=text.Replace("\r\n","\n").Replace('\r','\n');
            var items=new Input[clean.Length*2];
            for(int i=0;i<clean.Length;i++) {
                char c=clean[i]=='\n' ? '\r' : clean[i];
                Pair(items,2*i,new KeyInput { scan=c,flags=4 }); // Unicode UTF-16, including surrogate pairs
            }
            Send(items);
        }
        // The PC caret rests at the end of the phone's typed text. Keep unchanged suffixes
        // intact when autocorrect, selection, or a composition edits an earlier character.
        internal static void Edit(int suffix,int remove,string text) {
            string clean=text.Replace("\r\n","\n").Replace('\r','\n');
            int select=remove>0 ? 2+2*remove : 0;
            int delete=remove>0 && clean.Length==0 ? 2 : 0;
            var items=new Input[suffix*4+select+delete+clean.Length*2];
            int i=0;
            var left=new KeyInput {virtualKey=37,flags=1};
            for(int n=0;n<suffix;n++,i+=2)Pair(items,i,left);
            if(remove>0) {
                items[i].type=1;items[i++].value.key=new KeyInput {virtualKey=16};
                for(int n=0;n<remove;n++,i+=2)Pair(items,i,left);
                items[i].type=1;items[i++].value.key=new KeyInput {virtualKey=16,flags=2};
                if(delete>0){Pair(items,i,new KeyInput {virtualKey=8});i+=2;}
            }
            foreach(char ch in clean) {
                Pair(items,i,new KeyInput {scan=ch=='\n' ? '\r' : ch,flags=4});i+=2;
            }
            for(int n=0;n<suffix;n++,i+=2)Pair(items,i,new KeyInput {virtualKey=39,flags=1});
            if(items.Length!=0)Send(items);
        }
        internal static void Key(ushort vk,bool extended=false) {
            var items=new Input[2];Pair(items,0,new KeyInput {virtualKey=vk,flags=extended ? 1u : 0u});Send(items);
        }
        static void Pair(Input[] items,int i,KeyInput key) {
            items[i].type=items[i+1].type=1;items[i].value.key=key;
            key.flags|=2; items[i+1].value.key=key;
        }
        static void Send(Input[] items) {
            if(SendInput((uint)items.Length,items,Marshal.SizeOf(typeof(Input)))!=items.Length)
                throw new InvalidOperationException("Windows blocked typing in this field.");
        }
    }
}
