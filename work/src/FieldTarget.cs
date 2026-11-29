using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;

namespace PocketPointer {
    internal static class FieldTarget {
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr window);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window,StringBuilder name,int max);
        [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int GetWindowStyle(IntPtr window,int index);
        static readonly SemaphoreSlim provider=new SemaphoreSlim(1,1);

        internal static bool? AtCursor(bool checkFocus) {
            Point point=Cursor.Position;
            var window=WindowFromPoint(point);
            if(window==IntPtr.Zero || !IsWindowEnabled(window))return false;
            var cls=new StringBuilder(256);GetClassName(window,cls,cls.Capacity);
            string name=cls.ToString();
            if(name.Equals("Edit",StringComparison.OrdinalIgnoreCase) || name.StartsWith("RichEdit",StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("WindowsForms10.EDIT.",StringComparison.OrdinalIgnoreCase))
                return (GetWindowStyle(window,-16)&0x800)==0; // ES_READONLY
            // Accessibility providers belong to the target app. A slow provider must not freeze input.
            if(!provider.Wait(0))return null;
            var probe=Task.Run((Func<bool?>)(()=>{
                try {return Inspect(point,checkFocus);}
                catch(Exception){return null;}
                finally{provider.Release();}
            }));
            return probe.Wait(checkFocus?140:85) ? probe.Result : null;
        }

        static bool Inspect(Point position,bool checkFocus) {
            var point=new System.Windows.Point(position.X,position.Y);
            var item=AutomationElement.FromPoint(point);
            for(int level=0;item!=null && level<6;level++) {
                var answer=IsTextField(item,point);
                if(answer.HasValue)return answer.Value;
                item=TreeWalker.ControlViewWalker.GetParent(item);
            }
            if(checkFocus) {
                var focused=AutomationElement.FocusedElement;
                if(focused!=null && focused.Current.BoundingRectangle.Contains(point))
                    return IsTextField(focused,point)==true;
            }
            return false;
        }

        static bool? IsTextField(AutomationElement item,System.Windows.Point point) {
            if(!item.Current.IsEnabled)return false;
            var type=item.Current.ControlType;
            if(type==ControlType.Button || type==ControlType.Hyperlink || type==ControlType.CheckBox ||
               type==ControlType.RadioButton || type==ControlType.Slider || type==ControlType.ListItem)return false;
            if(type!=ControlType.Edit && type!=ControlType.Document && type!=ControlType.ComboBox)return null;
            object pattern;
            if(item.TryGetCurrentPattern(ValuePattern.Pattern,out pattern))
                return !((ValuePattern)pattern).Current.IsReadOnly;
            if(item.TryGetCurrentPattern(TextPattern.Pattern,out pattern)) {
                var range=((TextPattern)pattern).RangeFromPoint(point);
                if(range!=null) {
                    object readOnly=range.GetAttributeValue(TextPattern.IsReadOnlyAttribute);
                    if(readOnly is bool)return !(bool)readOnly;
                }
            }
            return type==ControlType.Edit;
        }
    }
}
