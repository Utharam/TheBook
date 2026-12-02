using PdfSharp;

namespace TheBook.Reports;

internal static class PdfLicenseInitializer
{
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Initialize() => PdfSharpLicense.SetAgplLicense();
}