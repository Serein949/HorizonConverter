namespace AeroflyConv.Core;

/// <summary>
/// The notice shown before the first conversion. The text is duplicated, in short form, for every
/// host (desktop dialog and phone dialog); the full terms live in <c>LICENSE</c> and <c>EULA.md</c>.
/// Bump <see cref="Version"/> whenever the wording changes so users are asked again.
/// </summary>
public static class Terms
{
    /// <summary>Agreement revision; stored with the acceptance.</summary>
    public const string Version = "1.2";

    /// <summary>Shown in the desktop dialog above the buttons.</summary>
    public const string English =
        "Horizon Converter is source-available software, licensed under the PolyForm Perimeter License 1.0.0 (LICENSE).\n\n" +
        "\u2022 Convert only files you created, own, or are authorised to modify.\n" +
        "\u2022 Do not use the output to infringe copyright, trademarks, or to bypass protection measures.\n" +
        "\u2022 The software is provided as is: back up your files before overwriting anything in the simulator.\n\n" +
        "By continuing you confirm that you hold the necessary rights for every file you convert.";

    /// <summary>Same confirmation, Chinese wording for the phone build.</summary>
    public const string Chinese =
        "Horizon Converter \u4ee5 PolyForm Perimeter 1.0.0 \u8bb8\u53ef\u53d1\u5e03\uff08\u89c1 LICENSE\uff09\u3002\n\n" +
        "\u2022 \u53ea\u8f6c\u6362\u4f60\u81ea\u5df1\u521b\u4f5c\u3001\u62e5\u6709\u6216\u5df2\u83b7\u6388\u6743\u4fee\u6539\u7684\u6587\u4ef6\u3002\n" +
        "\u2022 \u4e0d\u5f97\u7528\u8f6c\u6362\u7ed3\u679c\u4fb5\u72af\u8457\u4f5c\u6743\u3001\u5546\u6807\u6743\uff0c\u6216\u89c4\u907f\u4ed6\u4eba\u4ea7\u54c1\u7684\u4fdd\u62a4\u63aa\u65bd\u3002\n" +
        "\u2022 \u8f6f\u4ef6\u6309\u73b0\u72b6\u63d0\u4f9b\uff1a\u8986\u76d6\u6e38\u620f\u5185\u6587\u4ef6\u524d\u8bf7\u5148\u5907\u4efd\u3002\n\n" +
        "\u7ee7\u7eed\u5373\u8868\u793a\u4f60\u786e\u8ba4\uff1a\u5bf9\u6bcf\u4e00\u4e2a\u8981\u8f6c\u6362\u7684\u6587\u4ef6\u90fd\u62e5\u6709\u76f8\u5e94\u6743\u5229\u3002";

    /// <summary>One-line notice printed by the CLI when the notice has not been accepted.</summary>
    public const string CliNotice =
        "Horizon Converter is licensed under the PolyForm Perimeter License 1.0.0. " +
        "Pass --accept-terms (or set HORIZON_ACCEPT_TERMS=1) to confirm that you hold the rights " +
        "for the files you convert.";
}
