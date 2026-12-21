package local.droplink;
import javax.net.ssl.*;
import java.io.*;
import java.net.*;
import java.security.*;
import java.security.cert.X509Certificate;
import java.util.concurrent.*;
import java.util.Locale;

abstract class Peer {
    abstract boolean ask(String message) throws Exception;
    abstract void ready();
    abstract void progress(String message);
    abstract OutputStream open(String name) throws Exception;
    abstract void finishFile(boolean ok) throws Exception;
    private final Socket raw=new Socket();
    private DataOutputStream out;
    private final BlockingQueue<Integer> replies=new LinkedBlockingQueue<>(4);
    volatile boolean stopped;
    void close(){
        stopped=true;
        try{raw.close();}catch(Exception ignored){}
        replies.offer(-1);
    }
    private synchronized void frame(int type,byte[] data,int n,long size)throws IOException{
        out.writeByte(type);
        if(data!=null){out.writeInt(n);out.write(data,0,n);}
        if(type==1 && data!=null)out.writeLong(size);
        out.flush();
    }
    private void signal(int type)throws IOException{frame(type,null,0,0);}
    boolean send(String name,long size,InputStream source)throws Exception{
        byte[] bytes=name.getBytes("UTF-8");
        frame(1,bytes,bytes.length,size);
        int result=replies.take();
        if(result==3)return false;
        if(result!=2)throw new IOException("Connection closed");
        bytes=new byte[131072];
        long done=0,last=0;
        while(done<size){
            int n=source.read(bytes,0,(int)Math.min(bytes.length,size-done));
            if(n<0)throw new EOFException();
            if(n==0)continue;
            frame(4,bytes,n,0);done+=n;
            if(System.nanoTime()-last>180000000L){progress("Sending "+(int)(done*100.0/size)+"%  -  "+name);last=System.nanoTime();}
        }
        signal(5);
        if(replies.take()!=6)throw new IOException("Delivery unconfirmed");
        return true;
    }
    void connect(String ip)throws Exception{
        raw.connect(new InetSocketAddress(ip,48772),10000);
        raw.setTcpNoDelay(true);
        raw.setSoTimeout(15000);
        Channel channel=new Channel(raw.getInputStream(),raw.getOutputStream());
        DataInputStream in=new DataInputStream(channel.reader());
        out=new DataOutputStream(new BufferedOutputStream(channel.writer(),131072));
        String code=channel.code;
        raw.setSoTimeout(120000);
        if(!ask("Compare with the PC\n\n"+code+"\n\nPair only if both screens match."))return;
        signal(1);
        if(in.read()!=1)throw new IOException("Pairing declined");
        raw.setSoTimeout(0);
        ready();
        byte[] buf=new byte[131072];
        long total=0,done=0,last=0;
        String name="";
        OutputStream file=null;
        try{
            while(!stopped){
                int type=in.read();
                if(type<0)return;
                if(type==2||type==3||type==6){replies.add(type);continue;}
                if(type==5&&file!=null&&done==total){
                    file.close();finishFile(true);file=null;signal(6);
                    progress("Saved to Downloads/DropLink  -  "+name);continue;
                }
                if(type!=1&&type!=4)throw new IOException("Unexpected message");
                int n=in.readInt();
                if(n<1||n>buf.length)throw new IOException("Invalid length");
                in.readFully(buf,0,n);
                if(type==1&&file==null){
                    name=new String(buf,0,n,"UTF-8");total=in.readLong();done=0;
                    if(total<0||name.contains("/")||name.contains("\\")||name.equals(".")||name.equals("..")||name.contains("\0")||
                        !ask("Save to Downloads/DropLink?\n\n"+name+"\n"+total+" bytes")){
                        signal(3);continue;
                    }
                    file=open(name);signal(2);
                }else if(type==4&&file!=null&&n<=total-done){
                    file.write(buf,0,n);done+=n;
                    if(System.nanoTime()-last>180000000L){progress("Receiving "+(int)(done*100.0/total)+"%  -  "+name);last=System.nanoTime();}
                }else throw new IOException("Invalid transfer");
            }
        }finally{if(file!=null){try{file.close();}finally{finishFile(false);}}}
    }
}


