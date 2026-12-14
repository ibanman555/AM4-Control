using System;
using System.Threading.Tasks;

// A background layout read can see the next line on the existing input pipe.
// Never access UI Automation off the editor worker's own thread.
public static class AM4EditorInput
{
    public static Task<string> ReadAhead()
    {
        return Task.Run((Func<string>)Console.ReadLine);
    }
}
