using System;
using System.Collections.Generic;
using System.Linq;

internal sealed class DirectDial
{
    readonly Action<byte[]> send;
    // Transport subset from 187c26ed bridge/DirectDial.cs. No learn mode,
    // reply interception, shared command server or editor output.
    public DirectDial(Action<byte[]> send) { this.send=send; }

    static byte Checksum(byte[] frame)
    {
        int v=0;
        for (int i=0;i<frame.Length-2;i++) v^=frame[i];
        return (byte)(v&127);
    }
    public string Command(string line)
    {
        var fields=line.Split(' ');
        if (fields.Length!=5 || fields[0]!="DIRECT" || !int.TryParse(fields[1],out int block)
            || !int.TryParse(fields[2],out int param) || !int.TryParse(fields[3],out int action)
            || !int.TryParse(fields[4],out int count) || block<1 || block>16383 || param<0 || param>16383
            || (action!=2 && action!=3 && action!=5 && action!=7) || (action==2 ? count<0 || count>1 : count<1 || count>127) || (action==7 && count!=1)) return "DIRECT ERROR";
        byte[] f={240,0,1,116,21,1,(byte)(block&127),(byte)(block>>7),(byte)(param&127),(byte)(param>>7),(byte)action,0,0,0,0,0,0,247};
        if (action==2)
        {
            // MIDI-packed little-endian float32 0.0 or 1.0.
            Array.Resize(ref f,23);
            f[14]=4; f[16]=0; f[17]=0; f[18]=(byte)(count*16); f[19]=(byte)(count*3); f[20]=(byte)(count*120); f[22]=247;
            count=1;
        }
        f[^2]=Checksum(f);
        for(int i=0;i<count;i++) { send(f); }
        return "DIRECT SENT";
    }
}
