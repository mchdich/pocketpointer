using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace PocketPointer {
    internal sealed class LocalHttps : IDisposable {
        public readonly X509Certificate2 Server, Root;
        public readonly string Fingerprint, Name;
        public readonly byte[] Profile;
        LocalHttps(X509Certificate2 server,X509Certificate2 root) {
            Server=server;Root=root;Name=root.GetNameInfo(X509NameType.SimpleName,false);
            using(var sha=SHA256.Create()) Fingerprint=BitConverter.ToString(sha.ComputeHash(root.RawData)).Replace("-","");
            // A single public CA payload, with its signing key already discarded.
            string id="local.pocketpointer."+Fingerprint.ToLowerInvariant();
            string uuid=new Guid(root.GetCertHash().Take(16).ToArray()).ToString();
            var xml="<?xml version=\"1.0\" encoding=\"UTF-8\"?><plist version=\"1.0\"><dict>"+
                "<key>PayloadType</key><string>Configuration</string><key>PayloadVersion</key><integer>1</integer>"+
                "<key>PayloadIdentifier</key><string>"+id+"</string><key>PayloadUUID</key><string>"+uuid+"</string>"+
                "<key>PayloadDisplayName</key><string>"+Name+"</string><key>PayloadDescription</key><string>Trust this PC for Pocket Pointer motion aiming over local HTTPS. Compare the certificate fingerprint with the one on your PC.</string>"+
                "<key>PayloadContent</key><array><dict><key>PayloadType</key><string>com.apple.security.root</string>"+
                "<key>PayloadVersion</key><integer>1</integer><key>PayloadIdentifier</key><string>"+id+".cert</string>"+
                "<key>PayloadUUID</key><string>"+new Guid(root.GetCertHash().Skip(4).Take(16).ToArray())+"</string>"+
                "<key>PayloadDisplayName</key><string>"+Name+"</string><key>PayloadContent</key><data>"+
                Convert.ToBase64String(root.RawData)+"</data></dict></array></dict></plist>";
            Profile=Encoding.UTF8.GetBytes(xml);
        }
        internal static LocalHttps Open(IPAddress ip) {
            var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PocketPointer","tls");
            Directory.CreateDirectory(dir);
            string file=Path.Combine(dir,ip+".dat");
            if(File.Exists(file)) {
                var existing=Read(File.ReadAllBytes(file));
                using(var caKey=existing.Root.GetRSAPublicKey())
                using(var endpointKey=existing.Server.GetRSAPublicKey())
                    if(caKey.KeySize>=2048 && endpointKey.KeySize>=2048 && existing.Server.NotAfter>DateTime.Now.AddDays(2)) return existing;
                existing.Dispose();
            }
            var now=DateTimeOffset.UtcNow;
            var serial=new byte[16];
            using(var rng=RandomNumberGenerator.Create())rng.GetBytes(serial);
            serial[0]=(byte)((serial[0]&0x7f)|1);
            string tag=BitConverter.ToString(serial,1,4).Replace("-","");
            using(var signer=new RSACng(2048))
            using(var leafKey=new RSACng(2048)) {
                var caReq=new CertificateRequest("CN=Pocket Pointer "+tag,signer,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
                caReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(true,true,0,true));
                caReq.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign,true));
                caReq.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(caReq.PublicKey,false));
                using(var ca=caReq.CreateSelfSigned(now.AddDays(-1),now.AddYears(3))) {
                    var req=new CertificateRequest("CN="+ip,leafKey,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
                    var san=new SubjectAlternativeNameBuilder();san.AddIpAddress(ip);req.CertificateExtensions.Add(san.Build());
                    req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false,false,0,true));
                    req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature|X509KeyUsageFlags.KeyEncipherment,true));
                    req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection {new Oid("1.3.6.1.5.5.7.3.1")},false));
                    using(var signed=req.Create(ca,now.AddHours(-2),now.AddDays(365),serial))
                    using(var leaf=signed.CopyWithPrivateKey(leafKey))
                    using(var publicCA=new X509Certificate2(ca.RawData)) {
                        var certs=new X509Certificate2Collection();certs.Add(leaf);certs.Add(publicCA);
                        byte[] pfx=certs.Export(X509ContentType.Pfx,""),blob;
                        try {blob=ProtectedData.Protect(pfx,null,DataProtectionScope.CurrentUser);}
                        finally {Array.Clear(pfx,0,pfx.Length);}
                        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
                        try {
                            File.WriteAllBytes(temp,blob);
                            if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);
                        } finally {if(File.Exists(temp))File.Delete(temp);}
                        return Read(blob);
                    }
                }
            }
        }
        static LocalHttps Read(byte[] blob) {
            byte[] pfx=ProtectedData.Unprotect(blob,null,DataProtectionScope.CurrentUser);
            var certs=new X509Certificate2Collection();
            try {certs.Import(pfx,"",X509KeyStorageFlags.UserKeySet);}
            finally {Array.Clear(pfx,0,pfx.Length);}
            return new LocalHttps(certs.Cast<X509Certificate2>().Single(c=>c.HasPrivateKey),certs.Cast<X509Certificate2>().Single(c=>!c.HasPrivateKey));
        }
        public void Dispose(){Server.Dispose();Root.Dispose();}
    }
}
