package local.droplink;
import javax.crypto.*;
import javax.crypto.spec.*;
import java.io.*;
import java.nio.ByteBuffer;
import java.security.*;
import java.security.spec.*;
import java.util.Locale;

final class Channel {
    final DataInputStream wireIn;
    final DataOutputStream wireOut;
    final SecretKeySpec tx,rx;
    final String code;
    long sent,received;
    static byte[] derive(byte[] prk,String label)throws Exception{
        Mac mac=Mac.getInstance("HmacSHA256");
        mac.init(new SecretKeySpec(prk,"HmacSHA256"));
        mac.update(("DropLink/1/"+label).getBytes("US-ASCII"));
        return mac.doFinal(new byte[]{1});
    }
    Channel(InputStream in,OutputStream out)throws Exception{
        wireIn=new DataInputStream(new BufferedInputStream(in,131072));
        wireOut=new DataOutputStream(new BufferedOutputStream(out,131100));
        KeyPairGenerator gen=KeyPairGenerator.getInstance("EC");
        gen.initialize(new ECGenParameterSpec("secp256r1"));
        KeyPair pair=gen.generateKeyPair();
        byte[] mine=pair.getPublic().getEncoded(),theirs=new byte[91];
        if(mine.length!=91)throw new IOException("Unsupported key format");
        wireOut.write(mine);wireOut.flush();wireIn.readFully(theirs);
        KeyAgreement agree=KeyAgreement.getInstance("ECDH");
        agree.init(pair.getPrivate());
        agree.doPhase(KeyFactory.getInstance("EC").generatePublic(new X509EncodedKeySpec(theirs)),true);
        MessageDigest hash=MessageDigest.getInstance("SHA-256");hash.update(theirs);
        Mac extract=Mac.getInstance("HmacSHA256");
        extract.init(new SecretKeySpec(hash.digest(mine),"HmacSHA256"));
        byte[] prk=extract.doFinal(agree.generateSecret());
        tx=new SecretKeySpec(derive(prk,"guest"),"AES");
        rx=new SecretKeySpec(derive(prk,"host"),"AES");
        byte[] digest=derive(prk,"pair");
        StringBuilder s=new StringBuilder();
        for(int i=0;i<5;i++)s.append(String.format(Locale.US,"%02X",digest[i]));
        code=s.insert(5," ").toString();
    }
    static Cipher cipher(int mode,SecretKeySpec key,long counter)throws Exception{
        if(counter<=0)throw new IOException();
        Cipher c=Cipher.getInstance("AES/GCM/NoPadding");
        c.init(mode,key,new GCMParameterSpec(128,ByteBuffer.allocate(12).putInt(0).putLong(counter).array()));
        return c;
    }
    OutputStream writer(){
        return new OutputStream(){
            public void write(int b)throws IOException{write(new byte[]{(byte)b},0,1);}
            public void write(byte[] b,int off,int n)throws IOException{
                if(n==0)return;
                if(n>131072)throw new IOException();
                try{
                    byte[] encrypted=cipher(Cipher.ENCRYPT_MODE,tx,++sent).doFinal(b,off,n);
                    wireOut.writeInt(n);wireOut.write(encrypted);
                }catch(Exception e){throw new IOException(e);}
            }
            public void flush()throws IOException{wireOut.flush();}
        };
    }
    InputStream reader(){
        return new InputStream(){
            byte[] block=new byte[0];int pos;
            public int read()throws IOException{byte[] b=new byte[1];read(b,0,1);return b[0]&255;}
            public int read(byte[] b,int off,int len)throws IOException{
                if(len==0)return 0;
                if(pos==block.length){
                    int n=wireIn.readInt();
                    if(n<1||n>131072)throw new IOException("Invalid record");
                    byte[] data=new byte[n+16];wireIn.readFully(data);
                    try{block=cipher(Cipher.DECRYPT_MODE,rx,++received).doFinal(data);pos=0;}
                    catch(Exception e){throw new IOException(e);}
                }
                int n=Math.min(len,block.length-pos);
                System.arraycopy(block,pos,b,off,n);pos+=n;return n;
            }
        };
    }
}
