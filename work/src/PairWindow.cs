using System;
using System.Drawing;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using QRCoder;

namespace PocketPointer {
    internal static class Pairing {
        internal static int AllowLocalSubnet() {
            // Windows requests elevation only when the user chooses the firewall button.
            string application=Application.ExecutablePath.Replace("'","''");
            string script="$ErrorActionPreference='Stop';$app='"+application+"';"+
                "$name='PocketPointer-PhoneKeyboard-48624';$old=Get-NetFirewallRule -Name $name -ErrorAction SilentlyContinue;"+
                "if($old){$old|Set-NetFirewallRule -Enabled True -Direction Inbound -Action Allow -Profile Any -Program $app -Protocol TCP -LocalPort 48624 -RemoteAddress LocalSubnet -InterfaceType Wired,Wireless}"+
                "else{New-NetFirewallRule -Name $name -DisplayName 'Pocket Pointer - local phone keyboard' -Direction Inbound -Action Allow -Profile Any -Program $app -Protocol TCP -LocalPort 48624 -RemoteAddress LocalSubnet -InterfaceType Wired,Wireless | Out-Null}";
            string encoded=Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoProfile -NonInteractive -EncodedCommand "+encoded) {UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden};
            using(var process=Process.Start(start)) {process.WaitForExit();return process.ExitCode;}
        }
        internal static void LoadQrLibrary() {
            AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{
                if(new AssemblyName(e.Name).Name!="QRCoder")return null;
                using(var src=typeof(Pairing).Assembly.GetManifestResourceStream("QRCoder.dll"))
                using(var bytes=new MemoryStream()) {src.CopyTo(bytes);return Assembly.Load(bytes.ToArray());}
            };
        }
        internal static Bitmap DrawCode(string url) {
            using(var data=QRCodeGenerator.GenerateQrCode(url,QRCodeGenerator.ECCLevel.M))
            using(var code=new QRCode(data))return code.GetGraphic(1);
        }
    }
}
