using System;
using Rislo;
class DeviceTests {
    public static void Run(Action<bool,string> check){
        check(DeviceInfo.Clean(" AMD\t Ryzen\r\n| GPU \u202e ")=="AMD Ryzen GPU","device labels are single line");
        check(DeviceInfo.Clean(null)=="n.d."&&DeviceInfo.Clean("Default string")=="n.d.","unknown device fallback");
        check(DeviceInfo.Clean(new string('x',100)).Length==72,"bounded device label");
        check(DeviceInfo.CpuLoad(1,2,4)=="12.5%","CPU usage normalized to all logical CPUs");
        check(DeviceInfo.CpuLoad(0,1,1)=="0.0%"&&DeviceInfo.CpuLoad(10,1,1)=="100.0%","CPU bounds");
        check(DeviceInfo.CpuLoad(1,0,2)=="n.d."&&DeviceInfo.CpuLoad(1,1,0)=="n.d."&&DeviceInfo.CpuLoad(double.NaN,1,2)=="n.d.","CPU invalid sample");
        string usage=DeviceInfo.Usage();
        check(usage.StartsWith("Pilot | CPU ")&&usage.Contains(" | RAM "),"process counters readable or explicitly unavailable");
        check(!string.IsNullOrEmpty(DeviceInfo.Read()),"hardware inventory returns immediately");
    }
}
