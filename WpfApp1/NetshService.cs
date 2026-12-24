using System.Diagnostics;
using System.Text;

namespace WpfApp1;

/// <summary>netsh コマンドの実行結果。</summary>
public record NetshResult(bool Success, string Output);

/// <summary>
/// netsh によるIPv4設定の適用。
/// 以前は固定IP適用時にDNSが設定されていなかったため、ここでまとめて適用する。
/// </summary>
public static class NetshService
{
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(30);

    /// <summary>固定IP（とDNS）を適用する。DNSが両方空ならDNSは変更しない。</summary>
    public static async Task<NetshResult> SetStaticAsync(string interfaceName, NetworkSetting setting)
    {
        var log = new StringBuilder();

        var addressArgs = new List<string>
        {
            "interface", "ipv4", "set", "address",
            $"name={interfaceName}", "source=static",
            $"address={setting.IpAddress}", $"mask={setting.Subnet}",
        };
        if (string.IsNullOrWhiteSpace(setting.Gateway))
        {
            addressArgs.Add("gateway=none");
        }
        else
        {
            addressArgs.Add($"gateway={setting.Gateway}");
            addressArgs.Add("gwmetric=1");
        }

        var result = await RunAsync(addressArgs);
        log.AppendLine(result.Output);
        if (!result.Success) return new NetshResult(false, log.ToString().Trim());

        if (!string.IsNullOrWhiteSpace(setting.PrimaryDns))
        {
            result = await RunAsync(new[]
            {
                "interface", "ipv4", "set", "dnsservers",
                $"name={interfaceName}", "source=static",
                $"address={setting.PrimaryDns}", "register=primary", "validate=no",
            });
            log.AppendLine(result.Output);
            if (!result.Success) return new NetshResult(false, log.ToString().Trim());

            if (!string.IsNullOrWhiteSpace(setting.SecondaryDns))
            {
                result = await RunAsync(new[]
                {
                    "interface", "ipv4", "add", "dnsservers",
                    $"name={interfaceName}", $"address={setting.SecondaryDns}",
                    "index=2", "validate=no",
                });
                log.AppendLine(result.Output);
                if (!result.Success) return new NetshResult(false, log.ToString().Trim());
            }
        }

        return new NetshResult(true, log.ToString().Trim());
    }

    /// <summary>IPアドレスとDNSの両方をDHCPに戻す。</summary>
    public static async Task<NetshResult> SetDhcpAsync(string interfaceName)
    {
        var log = new StringBuilder();

        var result = await RunAsync(new[]
        {
            "interface", "ipv4", "set", "address",
            $"name={interfaceName}", "source=dhcp",
        });
        log.AppendLine(result.Output);
        if (!result.Success) return new NetshResult(false, log.ToString().Trim());

        result = await RunAsync(new[]
        {
            "interface", "ipv4", "set", "dnsservers",
            $"name={interfaceName}", "source=dhcp",
        });
        log.AppendLine(result.Output);
        return new NetshResult(result.Success, log.ToString().Trim());
    }

    private static async Task<NetshResult> RunAsync(IEnumerable<string> arguments)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "netsh",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            // netsh の出力はコンソールのコードページ（日本語環境ではCP932）。
            StandardOutputEncoding = Encoding.GetEncoding(932),
            StandardErrorEncoding = Encoding.GetEncoding(932),
        };
        foreach (var arg in arguments) psi.ArgumentList.Add(arg);

        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException("netsh を起動できませんでした。");

        // 標準出力と標準エラーを並行して読む（片方だけ読むとデッドロックしうる）。
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();

        using var cts = new CancellationTokenSource(CommandTimeout);
        try
        {
            await process.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { /* 終了済みなら無視 */ }
            return new NetshResult(false, "netsh がタイムアウトしました。");
        }

        var output = (await stdoutTask).Trim();
        var error = (await stderrTask).Trim();
        var combined = string.Join(Environment.NewLine,
            new[] { output, error }.Where(s => s.Length > 0));

        return new NetshResult(process.ExitCode == 0, combined);
    }
}
