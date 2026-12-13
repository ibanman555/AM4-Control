using System.Text;

// All commands come from the private inherited stdin. The engine never forwards
// incoming MIDI and cannot send arbitrary bytes supplied by the caller.
internal static class Wire
{
    public static readonly int[] Amp = {0,11,12,13,14,15,26,29,30,31,62,63,64,65,81,138,140,145};
    public static readonly int[] Blocks = {46,50,54,58,62,66,70,78,82,86,90,94,102,106,110,114,118,122,146};

    public static bool Run(string command, Action<byte[]> send)
    {
        var a=command.Split(' ');
        if(a.Length==2 && a[0]=="PRESET" && int.TryParse(a[1],out int program) && program is >=0 and <=103)
        {
            send(new byte[]{0xC0,(byte)program});
            return true;
        }
        if(a.Length==3 && a[0]=="SET" && int.TryParse(a[1],out int address) && Amp.Contains(address)
           && int.TryParse(a[2],out int target) && target is >=0 and <=1000)
        {
            // 0.2.53 Gain.Write: normalized float32 LE, packed into 7-bit data.
            var v=BitConverter.GetBytes(target/1000f);
            byte[] f={240,0,1,116,21,1,58,0,(byte)(address&127),(byte)(address>>7),2,0,0,0,4,0,
                (byte)(v[0]>>1),(byte)(((v[0]&1)<<6)|(v[1]>>2)),(byte)(((v[1]&3)<<5)|(v[2]>>3)),
                (byte)(((v[2]&7)<<4)|(v[3]>>4)),(byte)((v[3]&15)<<3),0,247};
            for(int i=0;i<f.Length-2;i++)f[^2]^=(byte)(f[i]&127);
            send(f); return true;
        }
        return a.Length==5 && int.TryParse(a[1],out int b) && Blocks.Contains(b)
            && new DirectDial(send).Command(command)=="DIRECT SENT";
    }
    public static int Word(byte[] f,int i)=>f[i]+128*f[i+1];
    public static bool Frame(byte[] f)
    {
        if(f.Length<18 || f[0]!=240 || f[1]!=0 || f[2]!=1 || f[3]!=116 || f[4]!=21 || f[5]!=1 ||
           f[^1]!=247 || f.Length!=18+(8*Word(f,14)+6)/7)return false;
        int xor=f[0];
        for(int i=1;i<f.Length-1;i++){ if(f[i]>127)return false; xor^=f[i]; }
        return (xor&127)==0;
    }
    internal record Display(int block,int address,int action,int value,string caption);
    public static Display Decode(byte[] f)
    {
        if(f.Length!=64 || !Frame(f) || f[11]!=0 || f[12]!=0 || f[13]!=0 || Word(f,14)!=40 ||
           f[10] is not (2 or 3 or 5 or 7 or 13))return null;
        Span<byte> data=stackalloc byte[40];
        int accumulator=0,bits=0,n=0;
        for(int i=16;i<62;i++){
            accumulator=(accumulator<<7)|f[i];bits+=7;
            if(bits>=8){bits-=8;data[n++]=(byte)(accumulator>>bits);}
        }
        int raw=data[0]+256*data[1];
        if(raw>65534)return null;
        var text=data[8..]; int end=text.IndexOf((byte)0);
        return new(Word(f,6),Word(f,8),f[10],(raw*1000+32767)/65534,
            Encoding.UTF8.GetString(end<0?text:text[..end]).Trim());
    }
}
