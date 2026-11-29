using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Security.Authentication;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace PocketPointer {
    internal sealed class PhoneServer : IDisposable {
        internal const int Port=48624;
        readonly TcpListener listener;
        readonly string token,authority;
        readonly byte[] page;
        readonly LocalHttps tls;
        public string CertificateName {get{return tls.Name;}}
        public string CertificateFingerprint {get{return tls.Fingerprint;}}
        readonly LiveTyping keyboard=new LiveTyping();
        readonly object gate=new object();
        readonly SemaphoreSlim capacity=new SemaphoreSlim(8);
        readonly Func<PhoneCommand,string> apply;
        IPAddress paired;
        long next=1;
        string previousReply,previousId;
        volatile bool stopped;
        public string Url { get {return "http://"+authority+"/#"+token;} }

        public bool Paired {get {lock(gate) return paired!=null;}}
        public static IPAddress LanAddress() {
            var networks=NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up &&
                n.NetworkInterfaceType!=NetworkInterfaceType.Loopback && n.NetworkInterfaceType!=NetworkInterfaceType.Tunnel)
                .OrderByDescending(n=>n.GetIPProperties().GatewayAddresses.Any(g=>!g.Address.Equals(IPAddress.Any)))
                .ThenByDescending(n=>n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211);
            foreach(var n in networks)
                foreach(var u in n.GetIPProperties().UnicastAddresses)
                    if(u.Address.AddressFamily==AddressFamily.InterNetwork) return u.Address;
            throw new InvalidOperationException("Connect the PC to Wi-Fi or Ethernet and try again.");
        }
        public PhoneServer(IPAddress address,Func<PhoneCommand,string> apply) {
            this.apply=apply;
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("phone.html"))
            using(var data=new MemoryStream()) {stream.CopyTo(data);page=data.ToArray();}
            var secret=new byte[24];
            using(var rng=RandomNumberGenerator.Create()) rng.GetBytes(secret);
            token=BitConverter.ToString(secret).Replace("-","").ToLowerInvariant();
            tls=LocalHttps.Open(address);
            listener=new TcpListener(address,Port);
            listener.Start(8);authority=listener.LocalEndpoint.ToString();
            Task.Run((Func<Task>)Accept);
        }
        async Task Accept() {
            try {
                while(!stopped) {
                    var socket=await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                    if(!capacity.Wait(0)) { socket.Close();continue; }
                    Dispatch(socket);
                }
            } catch(ObjectDisposedException) {} catch(SocketException) {}
        }
        async void Dispatch(TcpClient socket) {
            try { await Task.Run(()=>Handle(socket)).ConfigureAwait(false); }
            catch(AuthenticationException) {} catch(InvalidDataException) {} catch(IOException) {} catch(SocketException) {} catch(ObjectDisposedException) {}
            finally {socket.Close();capacity.Release();}
        }
        static string HeaderLine(Stream s,ref int remaining) {
            var line=new StringBuilder();
            while(--remaining>=0) {
                int c=s.ReadByte();
                if(c<0) throw new EndOfStreamException();
                if(c<32 && c!=10 && c!=13 && c!=9) throw new InvalidDataException("Invalid HTTP header");
                if(c==10) return line.ToString().TrimEnd('\r');
                line.Append((char)c);
            }
            throw new InvalidDataException("Headers too large");
        }
        void Handle(TcpClient socket) {
            socket.ReceiveTimeout=3000;socket.SendTimeout=3000;
            var prefix=new byte[1];
            if(socket.Client.Receive(prefix,0,1,SocketFlags.Peek)!=1)return;
            bool secure=prefix[0]==22;
            using(var raw=socket.GetStream()) {
                SslStream encrypted=null;
                try {
                    if(secure) {
                        encrypted=new SslStream(raw,true);
                        encrypted.AuthenticateAsServer(tls.Server,false,SslProtocols.Tls12,false);
                    }
                    using(var stream=new BufferedStream((Stream)encrypted??raw,8192)) {
                        var peer=((IPEndPoint)socket.Client.RemoteEndPoint).Address;
                        // Reuse the TLS connection for motion frames while the phone is active.
                        for(int i=0;i<512 && !stopped;i++)
                            if(!Serve(stream,peer,secure,i<511))break;
                    }
                } finally {if(encrypted!=null)encrypted.Dispose();}
            }
        }
        bool Serve(Stream stream,IPAddress peer,bool secure,bool reuse) {
                int budget=8192;
                string line=HeaderLine(stream,ref budget);
                var pieces=line.Split(' ');
                if(pieces.Length!=3) return false;
                var headers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                while((line=HeaderLine(stream,ref budget)).Length>0) {
                    int sep=line.IndexOf(':');if(sep<=0) return false;
                    headers[line.Substring(0,sep)]=line.Substring(sep+1).Trim();
                }
                string host,origin,key,content,length;
                if(!headers.TryGetValue("Host",out host) || host!=authority) {Reply(stream,403);return false;}
                string originHere=(secure?"https://":"http://")+authority;
                if(pieces[0]=="GET") {
                    if(pieces[1]=="/") {Reply(stream,200,page,"text/html; charset=utf-8");return false;}
                    if(pieces[1]=="/ready" && secure) {
                        Reply(stream,200,Encoding.ASCII.GetBytes("ready"),"text/plain",false,"Access-Control-Allow-Origin: http://"+authority+"\r\n");return false;
                    }
                    if(pieces[1]=="/setup/"+token+".mobileconfig") {
                        Reply(stream,200,tls.Profile,"application/x-apple-aspen-config",false,"Content-Disposition: attachment; filename=PocketPointer.mobileconfig\r\n");return false;
                    }
                }
                if(pieces[0]!="POST" || pieces[1]!="/input") {Reply(stream,404);return false;}
                int count;
                if(!headers.TryGetValue("Content-Type",out content) || !content.Split(';')[0].Trim().Equals("application/json",StringComparison.OrdinalIgnoreCase) ||
                    !headers.TryGetValue("Content-Length",out length) || !int.TryParse(length,out count) || count<=0 || count>24576) {
                    Reply(stream,400);return false;
                }
                var bytes=new byte[count];
                for(int read=0;read<count;) {
                    int n=stream.Read(bytes,read,count-read);if(n==0)return false;read+=n;
                }

                if(!headers.TryGetValue("X-Pocket-Key",out key) || !MatchesToken(key) ||
                    (headers.TryGetValue("Origin",out origin) && origin!=originHere)) {Reply(stream,403);return false;}
                var json=new JavaScriptSerializer { MaxJsonLength=24576,RecursionLimit=5 };
                PhoneCommand cmd;
                try {cmd=json.Deserialize<PhoneCommand>(new UTF8Encoding(false,true).GetString(bytes));}
                catch(Exception) {Reply(stream,400);return false;}
                if(cmd==null || cmd.action==null) {Reply(stream,400);return false;}
                string result;
                lock(gate) {
                    if(stopped || (paired!=null && !paired.Equals(peer))) {Reply(stream,403);return false;}
                    if(cmd.action=="hello") {
                        paired=peer;result=json.Serialize(new {ok=true,next=next});
                    } else if(paired==null) {Reply(stream,403);return false;}
                    else if(String.IsNullOrEmpty(cmd.id) || cmd.id.Length>80) {Reply(stream,400);return false;}
                    else if(cmd.seq==next-1 && previousReply!=null && cmd.id==previousId) result=previousReply;
                    else if(cmd.seq!=next) result=json.Serialize(new {ok=false,next=next,message="Page is out of sync. Reload and check your text."});
                    else {

                        string error=null;
                        bool? editable=null;
                        try {
                            if(cmd.action=="probeField") editable=FieldTarget.AtCursor(false);
                            else if(cmd.action=="beginTyping" || cmd.action=="liveEdit" || cmd.action=="liveKey") error=keyboard.Apply(cmd);
                            else {
                                error=cmd.action=="aim" && !secure ? "Open the HTTPS remote to aim." : apply(cmd);
                                if(cmd.action=="click" && error==null) editable=FieldTarget.AtCursor(true);
                            }
                        }
                        catch(Exception) {error="Windows could not finish that input. Check the selected field.";}
                        ++next;previousId=cmd.id;previousReply=result=json.Serialize(new {ok=error==null,message=error,next=next,editable=editable});
                    }
                }
                string connection;
                bool keep=secure && reuse && pieces[2]=="HTTP/1.1" && (!headers.TryGetValue("Connection",out connection) || !connection.Equals("close",StringComparison.OrdinalIgnoreCase));
                Reply(stream,200,Encoding.UTF8.GetBytes(result),"application/json",keep);
                return keep;
        }
        bool MatchesToken(string supplied) {
            if(token.Length!=supplied.Length)return false;
            int unequal=0;for(int i=0;i<token.Length;++i)unequal|=token[i]^supplied[i];
            return unequal==0;
        }
        void Reply(Stream stream,int code,byte[] body=null,string type="text/plain",bool keep=false,string extra="") {
            body=body??new byte[0];
            string reason=code==200?"OK":code==400?"Bad Request":code==403?"Forbidden":"Not Found";
            string head="HTTP/1.1 "+code+" "+reason+"\r\nContent-Type: "+type+"\r\nContent-Length: "+body.Length+"\r\n"+extra+
                "Cache-Control: no-store\r\nConnection: "+(keep?"keep-alive":"close")+"\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer"+
                "\r\nContent-Security-Policy: default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; connect-src 'self' https://"+authority+"; frame-ancestors 'none'; base-uri 'none'; form-action 'none'\r\n\r\n";
            var header=Encoding.ASCII.GetBytes(head);stream.Write(header,0,header.Length);
            stream.Write(body,0,body.Length);stream.Flush();
        }
        public void Dispose() { lock(gate)stopped=true;listener.Stop();tls.Dispose(); }
    }
}
