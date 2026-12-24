using QRCoder;
using QrManager.Application.Common.Interfaces;

namespace QrManager.Infrastructure.Services;

public sealed class QrCoderMatrixEncoder : IQrMatrixEncoder
{
    public bool[,] Encode(string text, bool highCorrection)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, highCorrection ? QRCodeGenerator.ECCLevel.H : QRCodeGenerator.ECCLevel.M, forceUtf8: true);
        var rows = data.ModuleMatrix;
        return QrMatrix.Trim(rows.Count, (row, column) => rows[row][column]);
    }
}
