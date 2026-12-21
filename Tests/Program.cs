using System.Net;
using System.Diagnostics;
using System.Security.Cryptography;
if(args.Contains("--discovery")){
    var ip=IPAddress.Parse("192.168.1.10");
    var request=System.Text.Encoding.ASCII.GetBytes("DropLink-Native-2");
    if(Link.DiscoveryReply(Link.Beacon,ip,[ip])!=Link.Beacon)throw new Exception();
    var packet=Link.DiscoveryReply(request,IPAddress.Loopback,[ip])!;
    Console.WriteLine(System.Text.Encoding.ASCII.GetString(packet));
    return;
}
var root=Path.Combine(Path.GetTempPath(),"DropLinkNativeTest"+Guid.NewGuid());
Directory.CreateDirectory(root);
var data=RandomNumberGenerator.GetBytes(1024*1024*8+22);
File.WriteAllBytes(Path.Combine(root,"binary.dat"),data);
File.WriteAllBytes(Path.Combine(root,"empty.txt"),[]);
File.WriteAllText(Path.Combine(root,"reject.txt"),"reject");
foreach(bool java in new[]{false,true}){
    string folder=Path.Combine(root,java?"Java":"PC");
    using var host=new Link{Folder=folder};
    using var client=new Link{Folder=Path.Combine(root,"Client")};
    string hostCode="",guestCode="";
    host.Ask=s=>{if(s.StartsWith("Compare"))hostCode=s.Split('\n')[2];return !s.Contains("reject.txt");};
    client.Ask=s=>{if(s.StartsWith("Compare"))guestCode=s.Split('\n')[2];return !s.Contains("reject.txt");};
    var ready=new ManualResetEventSlim();
    host.Ready=()=>ready.Set();
    host.Log=Console.WriteLine;
    var server=Task.Run(()=>{try{host.Run(null,true);}catch(Exception e){if(e is not IOException)Console.WriteLine(e);}finally{host.Dispose();}});
    await Task.Delay(300);
    Process? p=null;
    if(java){
        p=Process.Start(new ProcessStartInfo("java","-cp . local.droplink.Probe "+Convert.ToHexString(SHA256.HashData(data))) {RedirectStandardOutput=true,UseShellExecute=false,CreateNoWindow=true})!;
    }else{
        client.Ready=()=>Task.Run(()=>client.Send([Path.Combine(root,"binary.dat"),Path.Combine(root,"reject.txt")]));
        _=Task.Run(()=>{try{client.Run(IPAddress.Loopback,true);}catch(Exception ex){if(ex is not IOException)Console.WriteLine(ex);client.Dispose();}});
    }
    if(!ready.Wait(35000))throw new Exception("timeout");
    if(java)guestCode=p!.StandardOutput.ReadLine()!;
    if(hostCode!=guestCode||hostCode.Length!=11)throw new Exception("code mismatch");
    await Task.Run(()=>host.Send(new[]{"binary.dat","empty.txt","reject.txt"}.Select(n=>Path.Combine(root,n)).ToArray())).WaitAsync(TimeSpan.FromSeconds(25));
    for(int i=0;i<100&&!File.Exists(Path.Combine(folder,"binary.dat"));i++)await Task.Delay(100);
    if(!data.SequenceEqual(File.ReadAllBytes(Path.Combine(folder,"binary.dat")))||File.Exists(Path.Combine(folder,"reject.txt")))throw new Exception("host mismatch");
    if(!java&&(!data.SequenceEqual(File.ReadAllBytes(Path.Combine(client.Folder,"binary.dat")))||new FileInfo(Path.Combine(client.Folder,"empty.txt")).Length!=0||File.Exists(Path.Combine(client.Folder,"reject.txt"))))throw new Exception("client mismatch");
    host.Dispose();await server;
    if(java){await p!.WaitForExitAsync();if(p.ExitCode!=0)throw new Exception("Java failed");}
    Console.WriteLine((java?"Java":"Windows")+" PASS");
}
Directory.Delete(root,true);



