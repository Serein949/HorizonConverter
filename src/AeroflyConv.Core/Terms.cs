namespace AeroflyConv.Core;

/// <summary>
/// The end-user agreement shown before the first conversion. The text is duplicated, in short form,
/// for every host (desktop dialog and phone dialog); the full document lives in <c>EULA.md</c>.
/// Bump <see cref="Version"/> whenever the wording changes so users are asked again.
/// </summary>
public static class Terms
{
    /// <summary>Agreement revision; stored with the acceptance.</summary>
    public const string Version = "1.1";

    /// <summary>Shown in the desktop dialog above the buttons.</summary>
    public const string English =
        "Horizon Converter is proprietary software, licensed under the End User License Agreement (EULA.md).\n\n" +
        "• Convert only files you created, own, or are authorised to modify.\n" +
        "• Do not redistribute third-party aircraft, liveries, scenery, sounds or models you do not have rights to.\n" +
        "• Do not use the output to infringe copyright, trademarks, or to bypass protection measures.\n" +
        "• The software is provided as is: back up your files before overwriting anything in the simulator.\n\n" +
        "By continuing you confirm that you hold the necessary rights for every file you convert.";

    /// <summary>Same confirmation, Chinese wording for the phone build.</summary>
    public const string Chinese =
        "Horizon Converter 为专有软件，使用前须同意最终用户许可协议（EULA.md）。\n\n" +
        "• 只转换你自己创作、拥有或已获授权修改的文件。\n" +
        "• 不得再分发你无权处理的第三方机模、涂装、地景、音效或模型。\n" +
        "• 不得用转换结果侵犯著作权、商标权，或规避他人产品的保护措施。\n" +
        "• 软件按现状提供：覆盖游戏内文件前请先备份。\n\n" +
        "继续即表示你确认：对每一个要转换的文件都拥有相应权利。";

    /// <summary>One-line notice printed by the CLI when the agreement has not been accepted.</summary>
    public const string CliNotice =
        "Horizon Converter is proprietary software. Read EULA.md, then pass --accept-terms " +
        "(or set HORIZON_ACCEPT_TERMS=1) to confirm that you hold the rights for the files you convert.";
}
