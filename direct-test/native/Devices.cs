using System.Diagnostics;
using Windows.Devices.Enumeration;
using Windows.Devices.Midi;
internal sealed partial class Engine
{
    // Same Windows.Devices.Midi interface as the confirmed SD+ transport.
    // Require unambiguous physical friendly names; never fall back by index.
    internal static async Task<string> Find(bool input)
    {
        var all=await DeviceInformation.FindAllAsync(input?MidiInPort.GetDeviceSelector():MidiOutPort.GetDeviceSelector());
        return Unique(all.Select(x=>(x.Name,x.Id)),input?"AM4 MIDI In":"AM4 MIDI Out");
    }
    internal static bool Router()
    {
        foreach(string name in new[]{"AM4-Bridge-SDPlus","AM4-Bridge","AM4-Bridge-Direct-Full","AM4-Bridge-Direct-Gain"}){
            var list=Process.GetProcessesByName(name);
            foreach(var p in list)p.Dispose();
            if(list.Length>0)return true;
        }
        return false;
    }
    // Latch removal until the owner releases this route, even if the same ID
    // returns between two presence checks.
    internal sealed class PortWatch : IDisposable
    {
        readonly DeviceWatcher watcher;
        readonly string first, second;
        public volatile bool Removed;
        public PortWatch(bool input, string first, string second)
        {
            this.first = first;
            this.second = second;
            watcher = DeviceInformation.CreateWatcher(input ? MidiInPort.GetDeviceSelector() : MidiOutPort.GetDeviceSelector());
            watcher.Added += Added;
            watcher.Updated += Updated;
            watcher.Removed += OnRemoved;
            watcher.Start();
        }
        void Added(DeviceWatcher sender, DeviceInformation device) { }
        void Updated(DeviceWatcher sender, DeviceInformationUpdate device) { }
        void OnRemoved(DeviceWatcher sender, DeviceInformationUpdate device)
        {
            if (Matches(device.Id, first, second)) Removed = true;
        }
        public static bool Matches(string id, string first, string second)
        {
            return string.Equals(id, first, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(id, second, StringComparison.OrdinalIgnoreCase);
        }
        public void Dispose()
        {
            watcher.Removed -= OnRemoved;
            watcher.Added -= Added;
            watcher.Updated -= Updated;
            var status = watcher.Status;
            if (status == DeviceWatcherStatus.Started || status == DeviceWatcherStatus.EnumerationCompleted) watcher.Stop();
        }
    }

}
