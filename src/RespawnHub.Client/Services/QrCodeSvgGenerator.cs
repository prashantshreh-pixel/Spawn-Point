using Net.Codecrete.QrCodeGenerator;

namespace RespawnHub.Client.Services;

public static class QrCodeSvgGenerator
{
    public static string GenerateInlineSvg(string url, int border = 2)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return string.Empty;
        }

        var qr = QrCode.EncodeText(url, QrCode.Ecc.Medium);
        var fullSvg = qr.ToSvgString(border);

        var svgStart = fullSvg.IndexOf("<svg", StringComparison.OrdinalIgnoreCase);
        return svgStart >= 0 ? fullSvg[svgStart..] : fullSvg;
    }
}
