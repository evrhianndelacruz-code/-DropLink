using System.Security.Cryptography;
using System.Buffers.Binary;
using System.Text;

// Each connection generates fresh keys. Each direction has its own record counter.
sealed class Channel : Stream {
    readonly Stream wire;
    readonly AesGcm tx,rx;
    readonly byte[] input=new byte[131072],output=new byte[131072+20],cipher=new byte[131072+16];
    ulong sent,received;
    int offset,count;
    public string Code{get;}
    public Channel(Stream stream,bool host){
        wire=stream;
        using var local=ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        byte[] mine=local.ExportSubjectPublicKeyInfo(),theirs=new byte[91];
        if(mine.Length!=91)throw new CryptographicException();
        wire.Write(mine);wire.ReadExactly(theirs);
        using var remote=ECDiffieHellman.Create();
        remote.ImportSubjectPublicKeyInfo(theirs,out var bytes);
        if(bytes!=91||remote.ExportParameters(false).Curve.Oid.Value!=ECCurve.NamedCurves.nistP256.Oid.Value)throw new CryptographicException();
        byte[] salt=SHA256.HashData([..(host?mine:theirs),..(host?theirs:mine)]);
        byte[] secret=local.DeriveRawSecretAgreement(remote.PublicKey);
        byte[] derive(string label)=>HKDF.DeriveKey(HashAlgorithmName.SHA256,secret,32,salt,Encoding.ASCII.GetBytes("DropLink/1/"+label));
        tx=new AesGcm(derive(host?"host":"guest"),16);rx=new AesGcm(derive(host?"guest":"host"),16);
        Code=Convert.ToHexString(derive("pair"))[..10].Insert(5," ");
        CryptographicOperations.ZeroMemory(secret);
    }
    public override void Write(ReadOnlySpan<byte> buffer){
        if(buffer.IsEmpty)return;
        int n=buffer.Length;
        if(n>131072)throw new InvalidDataException();
        Span<byte> iv=stackalloc byte[12];iv.Clear();
        BinaryPrimitives.WriteUInt64BigEndian(iv[4..],checked(++sent));
        BinaryPrimitives.WriteInt32BigEndian(output,n);
        tx.Encrypt(iv,buffer,output.AsSpan(4,n),output.AsSpan(4+n,16));
        wire.Write(output,0,n+20);
    }
    public override int Read(Span<byte> buffer){
        if(offset==count){
            Span<byte> header=stackalloc byte[4];
            wire.ReadExactly(header);
            int n=BinaryPrimitives.ReadInt32BigEndian(header);
            if(n<=0||n>input.Length)throw new InvalidDataException();
            wire.ReadExactly(cipher,0,n+16);
            Span<byte> iv=stackalloc byte[12];iv.Clear();
            BinaryPrimitives.WriteUInt64BigEndian(iv[4..],checked(++received));
            rx.Decrypt(iv,cipher.AsSpan(0,n),cipher.AsSpan(n,16),input.AsSpan(0,n));
            offset=0;count=n;
        }
        int len=Math.Min(count-offset,buffer.Length);
        input.AsSpan(offset,len).CopyTo(buffer);offset+=len;return len;
    }
    public override void Write(byte[] b,int i,int n)=>Write(b.AsSpan(i,n));
    public override int Read(byte[] b,int i,int n)=>Read(b.AsSpan(i,n));
    protected override void Dispose(bool disposing){if(disposing){tx.Dispose();rx.Dispose();}base.Dispose(disposing);}
    public override bool CanRead=>true;
    public override bool CanWrite=>true;
    public override bool CanSeek=>false;
    public override long Length=>throw new NotSupportedException();
    public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
    public override void Flush()=>wire.Flush();
    public override long Seek(long n,SeekOrigin o)=>throw new NotSupportedException();
    public override void SetLength(long n)=>throw new NotSupportedException();
}
