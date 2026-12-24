#if !WIN7
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.Devices.Enumeration;

namespace EdgeDock
{
    // The Bluetooth devices paired with this computer.
    public class Paired { public string Name; public Guid Box; public bool Connected, Sounds; public int Battery = -1, Major; }
    public static class Blue
    {
        const string P = "System.Devices.Aep.", Level = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
        static T Get<T>(DeviceInformation d, string key, T other) { object v; return d.Properties.TryGetValue(key, out v) && v is T ? (T)v : other; }

        public static Task<List<Paired>> Read() { return Task.Run(() => ReadAll()); } // never on the thread that draws
        static async Task<List<Paired>> ReadAll()
        {
            var all = new List<Paired>();
            foreach (string protocol in new[] { "{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}", "{bb7bb05e-5972-42b5-94fc-76eaa7084d49}" }) // classic and low energy
            {
                var found = await Media.Wait(DeviceInformation.FindAllAsync(P + "ProtocolId:=\"" + protocol + "\" AND " + P + "IsPaired:=System.StructuredQueryType.Boolean#True",
                    new[] { P + "ContainerId", P + "IsConnected", P + "Bluetooth.Cod.Major" }, DeviceInformationKind.AssociationEndpoint));
                foreach (var d in found)
                {
                    if (string.IsNullOrEmpty(d.Name)) continue;
                    var box = Get(d, P + "ContainerId", Guid.Empty); bool on = Get(d, P + "IsConnected", false);
                    var same = all.FirstOrDefault(x => box != Guid.Empty && x.Box == box); // one thing that speaks both
                    if (same != null) { same.Connected |= on; continue; }
                    all.Add(new Paired { Name = d.Name, Box = box, Connected = on, Major = Get(d, P + "Bluetooth.Cod.Major", (ushort)0) });
                }
            }
            foreach (var x in all.Where(x => x.Connected && x.Box != Guid.Empty))
                foreach (var d in await Media.Wait(DeviceInformation.FindAllAsync("System.Devices.ContainerId:=\"" + x.Box.ToString("B") + "\"", new[] { Level }, DeviceInformationKind.Device)))
                {
                    int n = Get(d, Level, (byte)255);
                    if (n <= 100) x.Battery = Math.Max(x.Battery, n);
                }
            await Task.Run(() => { foreach (var x in all) if (x.Box != Guid.Empty) x.Sounds = x.Major == 4 || Sound.Headset(x.Box, null); });
            return all.OrderBy(x => !x.Connected).ThenBy(x => x.Name).ToList();
        }
    }
}
#endif
