using System.Collections.ObjectModel;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace WpfApp1;

/// <summary>
/// IP Changer: プリセットの保存と、netsh による固定IP／DHCPの切り替え。
/// </summary>
public partial class MainWindow : Window
{
    public ObservableCollection<NetworkSetting> Items { get; } = new();

    private readonly string _csvPath = Path.Combine(
        Path.GetDirectoryName(Environment.ProcessPath)!, "network_settings.csv");

    private bool _busy;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = this;
        LoadCsv();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        LoadInterfaces();
    }

    // ---------- プリセット（CSV） ----------

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        if (!TryReadForm(out var setting, out var error))
        {
            MessageBox.Show(error, "入力エラー", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // 同じIPのプリセットが既にあれば、上書きするか確認する。
        var existing = Items.FirstOrDefault(i =>
            string.Equals(i.IpAddress, setting.IpAddress, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            var answer = MessageBox.Show(
                $"IPアドレス {setting.IpAddress} のプリセットが既にあります。上書きしますか？",
                "確認", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;
            existing.CopyFrom(setting);
        }
        else
        {
            Items.Add(setting);
        }

        SaveCsv();
        SetStatus($"プリセットを保存しました（{Items.Count}件）");
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        var selected = NetworkListBox.SelectedItems.Cast<NetworkSetting>().ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show("削除する項目を選択してください。", "確認",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var answer = MessageBox.Show($"{selected.Count}件のプリセットを削除しますか？",
            "確認", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        foreach (var item in selected) Items.Remove(item);
        SaveCsv();
        SetStatus($"プリセットを削除しました（残り{Items.Count}件）");
    }

    private void ReloadCsv_Click(object sender, RoutedEventArgs e)
    {
        Items.Clear();
        LoadCsv();
        SetStatus($"プリセットを再読込しました（{Items.Count}件）");
    }

    private void SaveCsv()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_csvPath)!);
            var lines = new List<string> { "ip address,subnet,gateway,primary dns,secondary dns,name" };
            foreach (var item in Items)
            {
                lines.Add(string.Join(",",
                    EscapeCsv(item.IpAddress), EscapeCsv(item.Subnet), EscapeCsv(item.Gateway),
                    EscapeCsv(item.PrimaryDns), EscapeCsv(item.SecondaryDns), EscapeCsv(item.Name)));
            }

            // 書き込み途中で落ちても元のCSVが壊れないよう、一時ファイル経由で置き換える。
            var tempPath = _csvPath + ".tmp";
            File.WriteAllLines(tempPath, lines, Encoding.UTF8);
            File.Move(tempPath, _csvPath, overwrite: true);
        }
        catch (Exception ex)
        {
            MessageBox.Show("CSV保存に失敗しました\n" + ex.Message, "エラー",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void LoadCsv()
    {
        if (!File.Exists(_csvPath)) return;

        try
        {
            var lines = File.ReadAllLines(_csvPath, Encoding.UTF8);
            for (var i = 1; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;
                var values = ParseCsvLine(lines[i]);
                // 旧形式（5列）と新形式（6列、名前付き）の両方を受け付ける。
                if (values.Count is < 5 or > 6) continue;

                Items.Add(new NetworkSetting
                {
                    IpAddress = values[0].Trim(),
                    Subnet = values[1].Trim(),
                    Gateway = values[2].Trim(),
                    PrimaryDns = values[3].Trim(),
                    SecondaryDns = values[4].Trim(),
                    Name = values.Count == 6 ? values[5].Trim() : "",
                });
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("CSV読み込みに失敗しました。\n" + ex.Message, "エラー",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static string EscapeCsv(string value)
        => value.Contains(',') || value.Contains('"') || value.Contains('\n')
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;

    private static List<string> ParseCsvLine(string line)
    {
        var fields = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (inQuotes)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    inQuotes = false;
                }
                else
                {
                    current.Append(c);
                }
            }
            else if (c == '"')
            {
                inQuotes = true;
            }
            else if (c == ',')
            {
                fields.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }
        fields.Add(current.ToString());
        return fields;
    }

    // ---------- アダプタ ----------

    private void LoadInterface_Click(object sender, RoutedEventArgs e) => LoadInterfaces();

    private void LoadInterfaces()
    {
        var previousId = (NetworkComboBox.SelectedItem as NetworkAdapter)?.Id;
        NetworkComboBox.Items.Clear();

        var adapters = NetworkInterface.GetAllNetworkInterfaces()
            .Where(a => a.OperationalStatus == OperationalStatus.Up
                        && a.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .OrderBy(a => a.Name);

        foreach (var adapter in adapters)
        {
            NetworkComboBox.Items.Add(new NetworkAdapter
            {
                Name = $"{adapter.Name} ({adapter.Description})",
                InterfaceName = adapter.Name,
                Id = adapter.Id,
            });
        }

        if (NetworkComboBox.Items.Count == 0)
        {
            SetStatus("有効なネットワークアダプタが見つかりません");
            CurrentConfigTextBox.Text = "";
            return;
        }

        // 再読込前と同じアダプタがあれば選択を維持する。
        var index = 0;
        for (var i = 0; i < NetworkComboBox.Items.Count; i++)
        {
            if (((NetworkAdapter)NetworkComboBox.Items[i]).Id == previousId)
            {
                index = i;
                break;
            }
        }
        NetworkComboBox.SelectedIndex = index;
        UpdateCurrentConfig();
    }

    private void NetworkComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        => UpdateCurrentConfig();

    private void UpdateCurrentConfig()
    {
        if (NetworkComboBox.SelectedItem is not NetworkAdapter selected)
        {
            CurrentConfigTextBox.Text = "";
            return;
        }

        var nic = NetworkInterface.GetAllNetworkInterfaces()
            .FirstOrDefault(a => a.Id == selected.Id);
        if (nic is null)
        {
            CurrentConfigTextBox.Text = "アダプタ情報を取得できませんでした。";
            return;
        }

        var props = nic.GetIPProperties();
        var ipv4 = props.UnicastAddresses
            .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
        var gateways = props.GatewayAddresses
            .Where(g => g.Address.AddressFamily == AddressFamily.InterNetwork)
            .Select(g => g.Address.ToString());
        var dns = props.DnsAddresses
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => a.ToString());

        string dhcp;
        try
        {
            dhcp = props.GetIPv4Properties().IsDhcpEnabled ? "DHCP" : "固定IP";
        }
        catch
        {
            dhcp = "不明";
        }

        CurrentConfigTextBox.Text = string.Join(Environment.NewLine,
            $"方式: {dhcp}",
            $"IPアドレス: {ipv4?.Address} / {ipv4?.IPv4Mask}",
            $"ゲートウェイ: {string.Join(", ", gateways.DefaultIfEmpty("なし"))}",
            $"DNS: {string.Join(", ", dns.DefaultIfEmpty("なし"))}");
    }

    // ---------- 適用 ----------

    private async void SetStatic_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        if (NetworkComboBox.SelectedItem is not NetworkAdapter selected)
        {
            MessageBox.Show("ネットワークアダプタを選択してください。", "確認",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!TryReadForm(out var setting, out var error))
        {
            MessageBox.Show(error, "入力エラー", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var dnsText = string.IsNullOrWhiteSpace(setting.PrimaryDns)
            ? "変更しない"
            : setting.PrimaryDns + (string.IsNullOrWhiteSpace(setting.SecondaryDns)
                ? "" : $", {setting.SecondaryDns}");
        var confirm = MessageBox.Show(
            $"以下の設定を適用しますか？\n\n" +
            $"アダプタ: {selected.InterfaceName}\n" +
            $"IPアドレス: {setting.IpAddress}\n" +
            $"サブネット: {setting.Subnet}\n" +
            $"ゲートウェイ: {(string.IsNullOrWhiteSpace(setting.Gateway) ? "なし" : setting.Gateway)}\n" +
            $"DNS: {dnsText}\n\n" +
            "適用するとネットワーク接続が一時的に切断される場合があります。",
            "固定IPの適用", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        await ApplyAsync("固定IPを設定中…",
            () => NetshService.SetStaticAsync(selected.InterfaceName, setting),
            "固定IPアドレスを設定しました。");
    }

    private async void SetDhcp_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        if (NetworkComboBox.SelectedItem is not NetworkAdapter selected)
        {
            MessageBox.Show("ネットワークアダプタを選択してください。", "確認",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var confirm = MessageBox.Show(
            $"アダプタ「{selected.InterfaceName}」のIPアドレスとDNSをDHCPに戻しますか？",
            "DHCPへの変更", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        await ApplyAsync("DHCPに変更中…",
            () => NetshService.SetDhcpAsync(selected.InterfaceName),
            "DHCP設定に変更しました。");
    }

    private async Task ApplyAsync(string busyMessage, Func<Task<NetshResult>> action, string successMessage)
    {
        _busy = true;
        SetStaticButton.IsEnabled = false;
        SetDhcpButton.IsEnabled = false;
        SetStatus(busyMessage);
        try
        {
            var result = await action();
            if (result.Success)
            {
                SetStatus(successMessage);
                MessageBox.Show(successMessage, "完了",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                SetStatus("設定に失敗しました");
                MessageBox.Show("設定に失敗しました。\n" + result.Output, "エラー",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        catch (Exception ex)
        {
            SetStatus("エラーが発生しました");
            MessageBox.Show("エラーが発生しました。\n" + ex.Message, "エラー",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _busy = false;
            SetStaticButton.IsEnabled = true;
            SetDhcpButton.IsEnabled = true;
            UpdateCurrentConfig();
        }
    }

    // ---------- 入力検証 ----------

    /// <summary>フォームを読み取り、検証して正規化済みの設定を返す。</summary>
    private bool TryReadForm(out NetworkSetting setting, out string error)
    {
        setting = new NetworkSetting
        {
            Name = NameTextBox.Text.Trim(),
            IpAddress = IpAddressTextBox.Text.Trim(),
            Subnet = SubnetTextBox.Text.Trim(),
            Gateway = GatewayTextBox.Text.Trim(),
            PrimaryDns = PrimaryDnsTextBox.Text.Trim(),
            SecondaryDns = SecondaryDnsTextBox.Text.Trim(),
        };
        error = "";

        if (!IpAddressValidator.TryParseIPv4(setting.IpAddress, out var ip))
        {
            error = "IPアドレスをIPv4形式（例: 192.168.1.10）で入力してください。";
            return false;
        }
        if (!IpAddressValidator.TryParseSubnet(setting.Subnet, out var mask))
        {
            error = "サブネットはマスク形式（255.255.255.0）かCIDR表記（24）で入力してください。";
            return false;
        }
        // CIDR表記で入力された場合はマスク形式に直して保存・適用する。
        setting.Subnet = mask.ToString();

        if (IpAddressValidator.IsNetworkOrBroadcast(ip, mask))
        {
            error = "そのIPアドレスはネットワークアドレスまたはブロードキャストアドレスです。";
            return false;
        }

        if (!string.IsNullOrWhiteSpace(setting.Gateway))
        {
            if (!IpAddressValidator.TryParseIPv4(setting.Gateway, out var gateway))
            {
                error = "ゲートウェイをIPv4形式で入力してください。";
                return false;
            }
            if (!IpAddressValidator.IsInSameSubnet(ip, gateway, mask))
            {
                error = "ゲートウェイがIPアドレスと同じサブネット内にありません。";
                return false;
            }
        }

        if (!string.IsNullOrWhiteSpace(setting.PrimaryDns)
            && !IpAddressValidator.TryParseIPv4(setting.PrimaryDns, out _))
        {
            error = "優先DNSサーバーをIPv4形式で入力してください。";
            return false;
        }
        if (!string.IsNullOrWhiteSpace(setting.SecondaryDns))
        {
            if (string.IsNullOrWhiteSpace(setting.PrimaryDns))
            {
                error = "代替DNSサーバーだけの指定はできません。優先DNSも入力してください。";
                return false;
            }
            if (!IpAddressValidator.TryParseIPv4(setting.SecondaryDns, out _))
            {
                error = "代替DNSサーバーをIPv4形式で入力してください。";
                return false;
            }
        }

        return true;
    }

    private void NetworkListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (NetworkListBox.SelectedItem is NetworkSetting selected)
        {
            NameTextBox.Text = selected.Name;
            IpAddressTextBox.Text = selected.IpAddress;
            SubnetTextBox.Text = selected.Subnet;
            GatewayTextBox.Text = selected.Gateway;
            PrimaryDnsTextBox.Text = selected.PrimaryDns;
            SecondaryDnsTextBox.Text = selected.SecondaryDns;
        }
    }

    private void SetStatus(string message) => StatusText.Text = message;
}
