namespace WpfApp1;

/// <summary>コンボボックスに表示するネットワークアダプタ。</summary>
public class NetworkAdapter
{
    /// <summary>表示名（アダプタ名 + 説明）。</summary>
    public string Name { get; set; } = "";

    /// <summary>netsh の name= に渡すインターフェイス名。</summary>
    public string InterfaceName { get; set; } = "";

    /// <summary>アダプタのGUID。再読込時に選択を維持するために使う。</summary>
    public string Id { get; set; } = "";
}
