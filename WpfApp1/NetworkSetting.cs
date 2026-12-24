using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace WpfApp1;

/// <summary>保存するIP設定プリセット1件分。</summary>
public class NetworkSetting : INotifyPropertyChanged
{
    private string _name = "";
    private string _ipAddress = "";
    private string _subnet = "";
    private string _gateway = "";
    private string _primaryDns = "";
    private string _secondaryDns = "";

    /// <summary>プリセット名（任意）。旧CSVには無いため空でもよい。</summary>
    public string Name
    {
        get => _name;
        set { if (SetField(ref _name, value)) OnPropertyChanged(nameof(DisplayName)); }
    }

    public string IpAddress
    {
        get => _ipAddress;
        set { if (SetField(ref _ipAddress, value)) OnPropertyChanged(nameof(DisplayName)); }
    }

    public string Subnet
    {
        get => _subnet;
        set => SetField(ref _subnet, value);
    }

    public string Gateway
    {
        get => _gateway;
        set => SetField(ref _gateway, value);
    }

    public string PrimaryDns
    {
        get => _primaryDns;
        set => SetField(ref _primaryDns, value);
    }

    public string SecondaryDns
    {
        get => _secondaryDns;
        set => SetField(ref _secondaryDns, value);
    }

    /// <summary>一覧表示用。名前があれば名前、なければIPアドレス。</summary>
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? IpAddress : Name;

    public NetworkSetting Clone() => new()
    {
        Name = Name,
        IpAddress = IpAddress,
        Subnet = Subnet,
        Gateway = Gateway,
        PrimaryDns = PrimaryDns,
        SecondaryDns = SecondaryDns,
    };

    public void CopyFrom(NetworkSetting other)
    {
        Name = other.Name;
        IpAddress = other.IpAddress;
        Subnet = other.Subnet;
        Gateway = other.Gateway;
        PrimaryDns = other.PrimaryDns;
        SecondaryDns = other.SecondaryDns;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool SetField(ref string field, string value, [CallerMemberName] string? propertyName = null)
    {
        value ??= "";
        if (field == value) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
