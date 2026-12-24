#if !WIN7
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace EdgeDock
{
    // The Bluetooth devices paired with this computer.
    public class Paired { public string Name; public Guid Box; public bool Connected, Sounds; public int Battery = -1, Major; }
    public static class Blue
    {
        const string Box = "System.Devices.Aep.ContainerId", Level = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
        static T Get<T>(DeviceInformation d, string key, T other) { object v; return d.Properties.TryGetValue(key, out v) && v is T ? (T)v : other; }

        static async Task<Guid> BoxOf(string id)
        {
            var d = await Media.Wait(DeviceInformation.CreateFromIdAsync(id, new[] { Box }, DeviceInformationKind.AssociationEndpoint));
            return d == null ? Guid.Empty : Get(d, Box, Guid.Empty);
        }
        static async Task<List<Paired>> Classic()
        {
            var all = new List<Paired>();
            foreach (var d in await Media.Wait(DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelectorFromPairingState(true), new string[0])))
                using (var x = await Media.Wait(BluetoothDevice.FromIdAsync(d.Id)))
                    if (x != null && !string.IsNullOrEmpty(x.Name)) all.Add(new Paired { Name = x.Name, Box = await BoxOf(x.DeviceId), Connected = x.ConnectionStatus == BluetoothConnectionStatus.Connected, Major = (int)x.ClassOfDevice.MajorClass });
            return all;
        }
        static async Task<List<Paired>> LowEnergy()
        {
            var all = new List<Paired>();
            foreach (var d in await Media.Wait(DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true), new string[0])))
                using (var x = await Media.Wait(BluetoothLEDevice.FromIdAsync(d.Id)))
                    if (x != null && !string.IsNullOrEmpty(x.Name)) all.Add(new Paired { Name = x.Name, Box = await BoxOf(x.DeviceId), Connected = x.ConnectionStatus == BluetoothConnectionStatus.Connected });
            return all;
        }

        // Returns true when one has come or gone.
        public static bool Hear(List<Paired> all, Dictionary<Guid, bool> live)
        {
            bool any = false, on;
            foreach (var x in all) if (x.Sounds && live.TryGetValue(x.Box, out on) && on != x.Connected) { x.Connected = on; any = true; if (!on) x.Battery = -1; }
            return any;
        }

        public static Task<List<Paired>> Read() { return Task.Run(() => ReadAll()); } // never on the thread that draws
        static async Task<List<Paired>> ReadAll()
        {
            // Asking for the "association endpoints" waits half a minute for devices nearby, each time. These two lists answer at once.
            var parts = new[] { Classic(), LowEnergy() }; var end = Task.Delay(6000);
            var all = new List<Paired>();
            foreach (var part in parts)
            {
                if (await Task.WhenAny(part, end) == end) continue;
                try
                {
                    foreach (var d in await part)
                    {
                        var same = all.FirstOrDefault(x => d.Box != Guid.Empty && x.Box == d.Box); // one thing that speaks both
                        if (same != null) same.Connected |= d.Connected; else all.Add(d);
                    }
                }
                catch (Exception e) { Util.Log(e); }
            }
            foreach (var x in all.Where(x => x.Connected && x.Box != Guid.Empty))
                foreach (var d in await Media.Wait(DeviceInformation.FindAllAsync("System.Devices.ContainerId:=\"" + x.Box.ToString("B") + "\"", new[] { Level }, DeviceInformationKind.Device)))
                {
                    int n = Get(d, Level, (byte)255);
                    if (n <= 100) x.Battery = Math.Max(x.Battery, n);
                }
            await Task.Run(() => { foreach (var x in all) if (x.Box != Guid.Empty) x.Sounds = x.Major == 4 || Sound.Headset(x.Box, null); Hear(all, Sound.Live()); });
            return all.OrderBy(x => !x.Connected).ThenBy(x => x.Name).ToList();
        }
    }
}
#endif
