using System;
using System.Security.Cryptography;

namespace AvaloniauiForEasytier.Services;

/// <summary>
/// 生成和校验快速开始使用的四段对接码：AVAET-网络名-密码-校验码。
/// 网络名和密码各 6 位随机生成，取自不含易混字符的 32 符号表；校验码按位加权求和取模 32，用于手输错误时立即提示。
/// </summary>
public static class JoinCode
{
    /// <summary>对接码固定头，用于识别本应用生成的对接码。</summary>
    public const string Header = "AVAET";

    /// <summary>网络名与密码的位数。</summary>
    public const int SegmentLength = 6;

    /// <summary>实例名称前缀，避免与网络页手工配置的实例名冲突。</summary>
    public const string InstanceNamePrefix = "room-";

    /// <summary>32 符号表：数字与去掉 I、L、O、U 的大写字母，校验码也从中取值。</summary>
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    /// <summary>按位权重，全部为奇数，保证任意单字符错误都会改变校验和。</summary>
    private static readonly int[] Weights = { 1, 3, 5, 7, 9, 11, 13, 15, 17, 19, 21, 23, 25, 27, 29, 31 };

    /// <summary>
    /// 生成一段随机的网络名或密码。
    /// </summary>
    /// <returns>随机文本，类型为字符串，取值为符号表内的 6 位大写字母或数字。</returns>
    public static string GenerateSegment()
    {
        var chars = new char[SegmentLength];
        for (var index = 0; index < SegmentLength; index++)
        {
            chars[index] = Alphabet[RandomNumberGenerator.GetInt32(0, Alphabet.Length)];
        }

        return new string(chars);
    }

    /// <summary>
    /// 按网络名和密码拼出完整对接码。
    /// </summary>
    /// <param name="networkName">网络名，类型为字符串，取值为符号表内的 6 位大写字母或数字，不可为空，必填。</param>
    /// <param name="password">密码，类型为字符串，取值为符号表内的 6 位大写字母或数字，不可为空，必填。</param>
    /// <returns>完整对接码，类型为字符串，格式为 AVAET-网络名-密码-校验码。</returns>
    public static string Format(string networkName, string password)
    {
        return $"{Header}-{networkName}-{password}-{ComputeChecksum(networkName, password)}";
    }

    /// <summary>
    /// 解析用户输入的对接码；横杠为必需分隔符，各段忽略首尾空格，字母大小写不敏感。
    /// </summary>
    /// <param name="input">用户输入，类型为字符串可空值，取值为任意文本，可为空，非必填。</param>
    /// <returns>解析结果，类型为 JoinCodeParseResult；失败时包含可直接显示的失败原因。</returns>
    public static JoinCodeParseResult Parse(string? input)
    {
        var parts = (input ?? string.Empty).Split('-', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        // 网络名长度固定为 6 位，但横杠仍是必需的分隔符，段数不符直接提示格式。
        if (parts.Length != 4)
        {
            return JoinCodeParseResult.Failure($"对接码应为四段：{Header}-网络名-密码-校验码");
        }

        // 固定头不符说明不是本应用生成的对接码。
        if (!parts[0].Equals(Header, StringComparison.OrdinalIgnoreCase))
        {
            return JoinCodeParseResult.Failure($"对接码应以 {Header} 开头");
        }

        var networkName = parts[1].ToUpperInvariant();
        var password = parts[2].ToUpperInvariant();
        if (!IsSegment(networkName))
        {
            return JoinCodeParseResult.Failure($"网络名应为 {SegmentLength} 位字母数字（不含 I、L、O、U）");
        }

        if (!IsSegment(password))
        {
            return JoinCodeParseResult.Failure($"密码应为 {SegmentLength} 位字母数字（不含 I、L、O、U）");
        }

        var checksum = parts[3].ToUpperInvariant();
        if (checksum.Length != 1 || checksum[0] != ComputeChecksum(networkName, password))
        {
            return JoinCodeParseResult.Failure("对接码校验失败，请核对后重新输入");
        }

        return JoinCodeParseResult.Success(networkName, password);
    }

    /// <summary>
    /// 判断文本是否为符号表内的定长随机段。
    /// </summary>
    /// <param name="value">待判断文本，类型为字符串，取值为已转为大写的任意文本，不可为空，必填。</param>
    /// <returns>是否有效，类型为 bool。</returns>
    private static bool IsSegment(string value)
    {
        // 位数不符直接视为无效。
        if (value.Length != SegmentLength)
        {
            return false;
        }

        foreach (var character in value)
        {
            // 任一字符不在符号表内即无效。
            if (!Alphabet.Contains(character))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 计算校验码：对固定头、网络名和密码的每个字符按位加权求和后对符号表长度取模。
    /// </summary>
    /// <param name="networkName">网络名，类型为字符串，取值为符号表内的 6 位大写字母或数字，不可为空，必填。</param>
    /// <param name="password">密码，类型为字符串，取值为符号表内的 6 位大写字母或数字，不可为空，必填。</param>
    /// <returns>校验码字符，类型为 char。</returns>
    private static char ComputeChecksum(string networkName, string password)
    {
        var sum = 0;
        var index = 0;
        foreach (var character in Header + networkName + password)
        {
            sum += Alphabet.IndexOf(character) * Weights[index % Weights.Length];
            index++;
        }

        return Alphabet[sum % Alphabet.Length];
    }
}

/// <summary>
/// 表示对接码解析结果；成功时提供网络名、密码、完整对接码和实例名称。
/// </summary>
public sealed class JoinCodeParseResult
{
    /// <summary>
    /// 初始化解析结果。
    /// </summary>
    /// <param name="networkName">网络名，类型为字符串可空值；失败时为空，必填。</param>
    /// <param name="password">密码，类型为字符串可空值；失败时为空，必填。</param>
    /// <param name="errorMessage">失败原因，类型为字符串可空值；成功时为空，必填。</param>
    private JoinCodeParseResult(string? networkName, string? password, string? errorMessage)
    {
        NetworkName = networkName;
        Password = password;
        ErrorMessage = errorMessage;
    }

    /// <summary>获取解析是否成功。</summary>
    public bool IsSucceeded => NetworkName is not null;

    /// <summary>获取网络名（即虚拟网络名称）；失败时为空。</summary>
    public string? NetworkName { get; }

    /// <summary>获取密码（即认证密钥）；失败时为空。</summary>
    public string? Password { get; }

    /// <summary>获取失败原因；成功时为空。</summary>
    public string? ErrorMessage { get; }

    /// <summary>获取完整对接码显示文本，例如 AVAET-K7Q29X-M3PQ7D-T；失败时为空。</summary>
    public string? DisplayText => NetworkName is null || Password is null ? null : JoinCode.Format(NetworkName, Password);

    /// <summary>获取由网络名推导的实例名称；失败时为空。</summary>
    public string? InstanceName => NetworkName is null ? null : JoinCode.InstanceNamePrefix + NetworkName;

    /// <summary>
    /// 创建成功结果。
    /// </summary>
    /// <param name="networkName">网络名，类型为字符串，取值为符号表内的 6 位大写字母或数字，不可为空，必填。</param>
    /// <param name="password">密码，类型为字符串，取值为符号表内的 6 位大写字母或数字，不可为空，必填。</param>
    /// <returns>成功的解析结果，类型为 JoinCodeParseResult。</returns>
    internal static JoinCodeParseResult Success(string networkName, string password) => new(networkName, password, null);

    /// <summary>
    /// 创建失败结果。
    /// </summary>
    /// <param name="errorMessage">失败原因，类型为字符串，取值为非空提示文本，不可为空，必填。</param>
    /// <returns>失败的解析结果，类型为 JoinCodeParseResult。</returns>
    internal static JoinCodeParseResult Failure(string errorMessage) => new(null, null, errorMessage);
}
