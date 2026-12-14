// Only address pairs observed in an earlier EDIT>HW read and a matching
// HW>EDIT reply. This read path accepts no raw bytes or free-form addresses.
static class DisplayRead
{
    static readonly Dictionary<int,int[]> Recorded=new(){
        [58]=[0,3,8,11,12,13,14,15,26,30,31,46,62,63,64,65,66,67,68,69,81,133,140,145,148,149,150],
        [62]=[0,16,17,22,23,28,29,31,32,53,54,55,56],
        [66]=[0,1,3,11,12,15,19,20,23,39,40], [70]=[3],
        [78]=[0,1,3,12,14,16,21,26,33,34], [90]=[3], [94]=[0,3,11,12,13,15], [110]=[3], [118]=[3]
    };
    public static byte[] Request(Recipe recipe)
    {
        if(recipe==null)return null;
        var v=recipe.target.Split('/');
        if(v.Length!=2 || !int.TryParse(v[0],out int block) || !int.TryParse(v[1],out int address) ||
           !Recorded.TryGetValue(block,out var supported) || !supported.Contains(address) ||
           recipe.target!=$"{block}/{address}")return null;
        byte[] b=[240,0,1,116,21,1,(byte)block,0,(byte)(address&127),(byte)(address>>7),13,0,0,0,0,0,0,247];
        for(int i=0;i<b.Length-2;i++)b[^2]^=(byte)(b[i]&127);
        return Wire.Frame(b)?b:null;
    }
}
