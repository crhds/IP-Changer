using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Windows;

namespace WpfApp1;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        if (e.Args.Length >= 1 && e.Args[0] == "--test-loopback")
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var adapterName = e.Args.Length >= 2 ? e.Args[1] : "Loopback Test";
            var logPath = e.Args.Length >= 3
                ? e.Args[2]
                : Path.Combine(Path.GetTempPath(), "ipchanger-selftest.txt");
            int exitCode;
            try
            {
                File.WriteAllText(logPath, "self-test started\n", Encoding.UTF8);
                exitCode = await RunLoopbackSelfTestAsync(adapterName, logPath);
            }
            catch (Exception ex)
            {
                try { File.AppendAllText(logPath, "FATAL: " + ex + "\n", Encoding.UTF8); } catch { }
                exitCode = 2;
            }
            Shutdown(exitCode);
            return;
        }

        base.OnStartup(e);
        new MainWindow().Show();
    }

    private static async Task<int> RunLoopbackSelfTestAsync(string adapterName, string logPath)
    {
        var log = new StringBuilder();
        var ok = true;
        void Check(string label, bool condition)
        {
            log.AppendLine($"{(condition ? "PASS" : "FAIL")}: {label}");
            ok &= condition;
        }

        try
        {
            var setting = new NetworkSetting
            {
                Name = "self-test",
                IpAddress = "192.168.250.10",
                Subnet = "255.255.255.0",
                Gateway = "192.168.250.1",
                PrimaryDns = "1.1.1.1",
                SecondaryDns = "8.8.8.8",
            };

            var result = await NetshService.SetStaticAsync(adapterName, setting);
            log.AppendLine($"SetStatic success={result.Success} output={result.Output}");
            Check("固定IP適用コマンド成功", result.Success);
            await Task.Delay(1500);

            var (ip, mask, gateway, dns, dhcp) = ReadConfig(adapterName);
            log.AppendLine($"after static: ip={ip} mask={mask} gw={gateway} dns={string.Join(",", dns)} dhcp={dhcp}");
            Check("IPアドレスが設定された", ip == setting.IpAddress);
            Check("サブネットマスクが設定された", mask == setting.Subnet);
            Check("ゲートウェイが設定された", gateway == setting.Gateway);
            Check("優先DNSが設定された", dns.Contains(setting.PrimaryDns));
            Check("代替DNSが設定された", dns.Contains(setting.SecondaryDns));
            Check("DHCPが無効になった", dhcp == false);

            result = await NetshService.SetDhcpAsync(adapterName);
            log.AppendLine($"SetDhcp success={result.Success} output={result.Output}");
            Check("DHCP適用コマンド成功", result.Success);
            await Task.Delay(1500);

            (_, _, _, _, dhcp) = ReadConfig(adapterName);
            log.AppendLine($"after dhcp: dhcp={dhcp}");
            Check("DHCPが有効に戻った", dhcp == true);
        }
        catch (Exception ex)
        {
            log.AppendLine("EXCEPTION: " + ex);
            ok = false;
        }

        log.AppendLine(ok ? "ALL PASS" : "SOME FAILED");
        await File.WriteAllTextAsync(logPath, log.ToString(), Encoding.UTF8);
        return ok ? 0 : 1;
    }

    private static (string? Ip, string? Mask, string? Gateway, List<string> Dns, bool? Dhcp)
        ReadConfig(string adapterName)
    {
        var nic = NetworkInterface.GetAllNetworkInterfaces()
            .FirstOrDefault(a => a.Name == adapterName)
            ?? throw new InvalidOperationException($"アダプタ '{adapterName}' が見つかりません。");
        var props = nic.GetIPProperties();
        var ipv4 = props.UnicastAddresses
            .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
        var gateway = props.GatewayAddresses
            .FirstOrDefault(g => g.Address.AddressFamily == AddressFamily.InterNetwork)
            ?.Address.ToString();
        var dns = props.DnsAddresses
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => a.ToString()).ToList();
        bool? dhcp;
        try { dhcp = props.GetIPv4Properties().IsDhcpEnabled; }
        catch { dhcp = null; }
        return (ipv4?.Address.ToString(), ipv4?.IPv4Mask.ToString(), gateway, dns, dhcp);
    }
}
