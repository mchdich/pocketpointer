using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;

namespace PocketPointer {
    // Only inspect focus after this remote clicks. No global input hook is needed.
    internal sealed class KeyboardAssistant : IDisposable {
        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();
        readonly KeyWindow keys;
        int request;
        bool disposed, inspecting, pending;

        public KeyboardAssistant(Action<string> report) { keys=new KeyWindow(report); }
        public void Open() {
            if (disposed || keys.IsDisplayed) return;
            keys.OpenAt(Cursor.Position);
        }
        static bool IsEditable() {
            try {
                var field=AutomationElement.FocusedElement;
                if (field==null || !field.Current.IsEnabled || !field.Current.HasKeyboardFocus) return false;
                object pattern;
                if (field.TryGetCurrentPattern(ValuePattern.Pattern,out pattern))
                    return !((ValuePattern)pattern).Current.IsReadOnly;
                var type=field.Current.ControlType;
                if (type!=ControlType.Edit && type!=ControlType.Document && type!=ControlType.ComboBox) return false;
                if (field.TryGetCurrentPattern(TextPattern.Pattern,out pattern)) {
                    var selection=((TextPattern)pattern).GetSelection();
                    if (selection.Length>0) {
                        object readOnly=selection[0].GetAttributeValue(TextPattern.IsReadOnlyAttribute);
                        if (readOnly is bool) return !(bool)readOnly;
                    }
                }
                return type==ControlType.Edit;
            } catch (ElementNotAvailableException) { return false; }
              catch (InvalidOperationException) { return false; }
              catch (COMException) { return false; }
              catch (UnauthorizedAccessException) { return false; }
        }
        public async void AfterClick() {
            int click=++request;
            if (disposed || keys.IsDisplayed) return;
            // Allow the target to process Windows mouse messages and transfer focus.
            await Task.Delay(130);
            if (disposed || click!=request || keys.IsDisplayed) return;
            if (inspecting) { pending=true; return; }
            inspecting=true;
            try {
                var foreground=GetForegroundWindow();
                bool editable=await Task.Run((Func<bool>)IsEditable);
                if (!disposed && click==request && foreground!=IntPtr.Zero && foreground==GetForegroundWindow() && editable) Open();
            } catch (Exception) {
                // Some apps have unavailable accessibility providers; the phone button still works.
            } finally {
                inspecting=false;
                if (pending && !disposed) { pending=false; AfterClick(); }
            }
        }
        public void Dispose() { disposed=true; ++request; keys.Dispose(); }
    }
}
