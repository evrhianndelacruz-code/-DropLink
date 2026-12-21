using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

class Link : IDisposable {
    public const int Port=48772;
    public static readonly byte[] Beacon=Encoding.ASCII.GetBytes("DropLink-Native-1");
    public static bool Private(IPAddress a)=>a.GetAddressBytes() is [192,168,_,_] or [10,_,_,_] or [172,>=16 and <=31,_,_];
    public static IPAddress[] Ips()=>NetworkInterface.GetAllNetworkInterfaces()
        .Where(n=>n.OperationalStatus==OperationalStatus.Up).OrderByDescending(n=>n.GetIPProperties().GatewayAddresses.Count)
        .SelectMany(n=>n.GetIPProperties().UnicastAddresses).Select(x=>x.Address).Where(Private).Distinct().ToArray();
    readonly TcpClient tcp=new();
    TcpListener? listener;
    UdpClient? beacon;
    Channel io=null!;
    readonly object writing=new();
    public Action<string> Log=delegate{};
    public Action<string> Progress=delegate{};
    public Func<string,bool> Ask=_=>false;
    public Action Ready=delegate{};
    public string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads","DropLink");
    volatile bool closed;
    readonly AutoResetEvent reply=new(false);
    int answer,sending;
    TcpClient? accepted;
    public void Dispose(){
        closed=true;listener?.Stop();beacon?.Dispose();tcp.Dispose();accepted?.Dispose();reply.Set();
    }
    const string DiscoveryV2="DropLink-Native-2";
    internal static byte[]? DiscoveryReply(byte[] request,IPAddress sender,IPAddress[] ips){
        if(!Private(sender)&&!IPAddress.IsLoopback(sender))return null;
        if(request.SequenceEqual(Beacon))return Beacon;
        if(!request.SequenceEqual(Encoding.ASCII.GetBytes(DiscoveryV2)))return null;
        // Preserve the route on multi-adapter PCs, but prefer the LAN IP for local emulators.
        var lan=ips.FirstOrDefault(Private);
        if(!IPAddress.IsLoopback(sender)&&!ips.Contains(sender)){
            try{
                using var route=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp);
                route.Connect(sender,Port);
                var local=((IPEndPoint)route.LocalEndPoint!).Address;
                if(Private(local)&&ips.Contains(local))lan=local;
            }catch(SocketException){}
        }
        return lan==null?null:Encoding.ASCII.GetBytes(DiscoveryV2+" "+lan);
    }
    void Announce(){
        try{
            using var udp=new UdpClient(new IPEndPoint(IPAddress.Any,Port));
            beacon=udp;
            var addresses=Ips();
            udp.Client.ReceiveTimeout=1500;
            while(!closed){
                try{
                    var from=new IPEndPoint(IPAddress.Any,0);
                    var request=udp.Receive(ref from);
                    var response=DiscoveryReply(request,from.Address,addresses);
                    if(response!=null)udp.Send(response,response.Length,from);
                }catch(SocketException e)when(e.SocketErrorCode==SocketError.TimedOut){}
            }
        }catch(Exception){if(!closed)Log("Discovery unavailable. Enter the IP address manually.");}
    }
    public void Run(IPAddress? dest,bool test=false){
        bool host=dest==null;
        TcpClient client=tcp;
        if(host){
            listener=new TcpListener(test?IPAddress.Loopback:IPAddress.Any,Port);
            listener.Start();
            if(closed){listener.Stop();return;}
            if(!test)Task.Run(Announce);
            while(true){
                accepted=listener.AcceptTcpClient();
                var address=((IPEndPoint)accepted.Client.RemoteEndPoint!).Address;
                if(test||Private(address)||IPAddress.IsLoopback(address))break;
                accepted.Dispose();
            }
            client=accepted;
        }else tcp.ConnectAsync(dest!,Port).WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
        if(closed){client.Dispose();return;}
        client.NoDelay=true;
        client.ReceiveTimeout=client.SendTimeout=15000;
        var remote=((IPEndPoint)client.Client.RemoteEndPoint!).Address;
        Log("Pairing with "+remote);
        using var channel=new Channel(client.GetStream(),host);
        io=channel;
        string code=io.Code;
        client.ReceiveTimeout=120000;
        if(!Ask($"Compare with {remote}\n\n{code}\n\nPair only if both screens match. Allow this connection?"))return;
        io.WriteByte(1);
        if(io.ReadByte()!=1)throw new IOException("Pairing declined.");
        beacon?.Dispose();listener?.Stop();client.ReceiveTimeout=0;
        Log("Connected to "+remote);Ready();
        Receive();
    }
    void Write(byte type,byte[]? data=null,int length=0,long size=0){
        lock(writing){
            io.WriteByte(type);
            if(data==null)return;
            Span<byte> b=stackalloc byte[8];
            BinaryPrimitives.WriteInt32BigEndian(b,length);io.Write(b[..4]);io.Write(data,0,length);
            if(type==1){BinaryPrimitives.WriteInt64BigEndian(b,size);io.Write(b);}
        }
    }
    int Wait(){
        reply.WaitOne();if(closed)throw new IOException();return answer;
    }
    public void Send(string[] paths){
        if(Interlocked.Exchange(ref sending,1)!=0){Log("Finish the current batch first.");return;}
        try{
            byte[] data=new byte[131072];
            foreach(string path in paths){
                string name=Path.GetFileName(path);
                using var file=File.OpenRead(path);
                var bytes=Encoding.UTF8.GetBytes(name);
                Log("Waiting for approval · "+name);
                Write(1,bytes,bytes.Length,file.Length);
                int result=Wait();
                if(result==3){Log("Declined · "+name);continue;}
                if(result!=2)throw new InvalidDataException();
                long total=file.Length;
                var clock=Stopwatch.StartNew();
                while(file.Position<total){
                    int n=file.Read(data,0,(int)Math.Min(total-file.Position,data.Length));
                    if(n==0)throw new EndOfStreamException();
                    Write(4,data,n);
                    if(clock.ElapsedMilliseconds>180){Progress($"Sending   {100.0*file.Position/total:0}%   ·   {name}");clock.Restart();}
                }
                Write(5);
                if(Wait()!=6)throw new InvalidDataException();
                Log("Delivered · "+name);
            }
        }finally{sending=0;Progress("");}
    }
    void Receive(){
        FileStream? output=null;
        string? temp=null;
        string name="";
        long total=0;
        var clock=Stopwatch.StartNew();
        byte[] data=new byte[131072],b=new byte[8];
        try{
            while(!closed){
                int type=io.ReadByte();
                if(type<0)return;
                if(type is 2 or 3 or 6){answer=type;reply.Set();continue;}
                if(type==5&&output!=null&&output.Position==total){
                    output.Dispose();output=null;
                    var target=Path.Combine(Folder,name);
                    for(int i=1;File.Exists(target)||Directory.Exists(target);i++)
                        target=Path.Combine(Folder,$"{Path.GetFileNameWithoutExtension(name)} ({i}){Path.GetExtension(name)}");
                    if(OperatingSystem.IsWindows())File.WriteAllText(temp!+":Zone.Identifier","[ZoneTransfer]\r\nZoneId=3\r\n");
                    File.Move(temp!,target);temp=null;Write(6);
                    Progress("");Log("Saved · "+Path.GetFileName(target));continue;
                }
                if(type!=1&&type!=4)throw new InvalidDataException();
                io.ReadExactly(b,0,4);
                int n=BinaryPrimitives.ReadInt32BigEndian(b);
                if(n<1||n>data.Length)throw new InvalidDataException();
                io.ReadExactly(data,0,n);
                if(type==1&&output==null){
                    name=Encoding.UTF8.GetString(data,0,n);
                    io.ReadExactly(b);total=BinaryPrimitives.ReadInt64BigEndian(b);
                    if(total<0||name.Length>180||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||
                       name.Trim(' ','.')!=name||System.Text.RegularExpressions.Regex.IsMatch(name,@"^(CON|AUX|PRN|NUL|COM\d|LPT\d)(\.|$)",System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                       ||!Ask($"Receive this file?\n\n{name}\n{total:N0} bytes\n\nSave in {Folder}")){
                        Write(3);continue;
                    }
                    Directory.CreateDirectory(Folder);
                    temp=Path.Combine(Folder,Guid.NewGuid()+".part");
                    output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                    Write(2);
                }else if(type==4&&output!=null&&n<=total-output.Position){
                    output.Write(data,0,n);
                    if(clock.ElapsedMilliseconds>180){Progress($"Receiving   {100.0*output.Position/total:0}%   ·   {name}");clock.Restart();}
                }else throw new InvalidDataException();
            }
        }finally{output?.Dispose();if(temp!=null)File.Delete(temp);}
    }
}

