using System;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Mnema.Server.Helpers;

public static class CertificateHelper
{
    public static X509Certificate2 LoadOrCreateX509Certificate2(string certificateFilePath)
    {
        if (!File.Exists(certificateFilePath))
        {
            using var rsa = RSA.Create(4096);
            var request = new CertificateRequest("CN=Mnema Data Protection", rsa,
                HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

            using var cert = request.CreateSelfSigned( DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(100));

            var tmp = certificateFilePath + ".tmp";
            File.Delete(tmp);

            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };

            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using (var fs = new FileStream(tmp, options))
            {
                fs.Write(cert.Export(X509ContentType.Pfx));
            }

            File.Move(tmp, certificateFilePath);

        }

        return X509CertificateLoader.LoadPkcs12FromFile(certificateFilePath, null);
    }
}
