package local.droplink;
import java.io.*;
import java.security.*;
import java.util.*;
public class Probe extends Peer{
    ByteArrayOutputStream bytes;
    String expected,name;
    int count;
    boolean ask(String s){if(s.startsWith("Compare"))System.out.println(s.split("\n")[2]);return !s.contains("reject.txt");}
    void ready(){}
    void progress(String text){}
    OutputStream open(String n){name=n;return bytes=new ByteArrayOutputStream();}
    void finishFile(boolean ok)throws Exception{
        byte[] data=bytes.toByteArray();
        if(!ok)throw new Exception();
        if(name.equals("binary.dat")){
            if(!HexFormat.of().withUpperCase().formatHex(MessageDigest.getInstance("SHA-256").digest(data)).equals(expected))throw new Exception("mismatch");
            new Thread(()->{try{if(!send("binary.dat",data.length,new ByteArrayInputStream(data)))throw new Exception();}catch(Exception e){e.printStackTrace();}}).start();
        }else if(!name.equals("empty.txt")||data.length!=0)throw new Exception();
        count++;
    }
    public static void main(String[] args)throws Exception{
        Probe probe=new Probe();probe.expected=args[0];try{probe.connect("127.0.0.1");}catch(EOFException closed){}if(probe.count!=2)throw new Exception("missing file");
    }
}

