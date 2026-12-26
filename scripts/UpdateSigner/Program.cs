using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Ember;

// The private key lives in the current Windows user's CNG store.
// Never provision a replacement implicitly when publishing.
const string KeyName="EmberLens.Release.v1";
if(args is ["init"])
{
    if(!CngKey.Exists(KeyName))
    {
        using var created=CngKey.Create(CngAlgorithm.ECDsaP256,KeyName,new CngKeyCreationParameters {
            KeyUsage=CngKeyUsages.Signing,ExportPolicy=CngExportPolicies.None
        });
    }
    using var stored=CngKey.Open(KeyName);
    using var key=new ECDsaCng(stored);
    Console.WriteLine(Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()));
    return;
}
if(args is not ["sign",var folder,var version,var notes])
    throw new ArgumentException("Usage: sign <build directory> <version> <release summary>");
using var handle=CngKey.Open(KeyName);
using var signer=new ECDsaCng(handle);
if(Convert.ToBase64String(signer.ExportSubjectPublicKeyInfo())!=UpdateRelease.PublicKey)
    throw new CryptographicException("Signing identity does not match client.");
var files=new List<UpdateFile>();
foreach(var line in File.ReadAllLines(Path.Combine(folder,"SHA256SUMS.txt")))
{
    var pair=line.Split("  ",StringSplitOptions.None);
    if(pair.Length!=2||!UpdateRelease.Names(version).Contains(pair[1]))throw new InvalidDataException("Unexpected package.");
    var file=Path.Combine(folder,UpdateRelease.Contents.Contains(pair[1])?"app":"",pair[1]);
    using var input=File.OpenRead(file);
    var digest=Convert.ToHexStringLower(SHA256.HashData(input));
    if(digest!=pair[0])throw new InvalidDataException("Checksum mismatch: "+pair[1]);
    if(pair[1].EndsWith(".exe",StringComparison.Ordinal))
    {
        var info=FileVersionInfo.GetVersionInfo(file);
        if($"{info.FileMajorPart}.{info.FileMinorPart}.{info.FileBuildPart}"!=version)
            throw new InvalidDataException("Executable version mismatch.");
    }
    files.Add(new(pair[1],input.Length,digest));
}
var release=new UpdateRelease(UpdateRelease.Product,version,notes,files.ToArray());
var payload=JsonSerializer.SerializeToUtf8Bytes(release);
var signature=signer.SignData(payload,HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
var signed=JsonSerializer.SerializeToUtf8Bytes(new UpdateEnvelope(payload,signature));
UpdateRelease.Verify(signed);
File.WriteAllBytes(Path.Combine(folder,UpdateRelease.Feed),signed);
Console.WriteLine("Verified signed update manifest for "+version);
