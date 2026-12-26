using System.Security.Cryptography;
using System.Text.Json;

namespace Ember;

internal sealed record UpdateFile(string Name,long Bytes,string Sha256);
internal sealed record UpdateEnvelope(byte[] Payload,byte[] Signature);
internal sealed record UpdateRelease(string Id,string Version,string Notes,UpdateFile[] Files)
{
    internal const string PublicKey="MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEnQMBny/d1kFXUT/+5i88ObOOLsJo8UXkY9z9mRg0PsZTWciO+uBmfQOUTdyvRqqYpw5Dp92G47U4yNoPG/ydhw==";
    internal const string Product="EmberLens/windows-x64/stable/v1";
    internal const string Feed="update-v1.json";
    internal const int MaxManifest=16384;
    internal static readonly string[] Contents=["EmberLens.exe","LICENSE","NOTICE.txt","README.md"];
    internal static string[] Names(string v)=>[..Contents,$"EmberLens-{v}-Setup-x64.exe",$"EmberLens-{v}-win-x64.zip"];
    internal UpdateFile Package(bool installed)=>Files.Single(x=>x.Name==Names(Version)[installed?4:5]);
    internal UpdateFile Executable(bool installed)=>installed?Package(true):Files.Single(x=>x.Name=="EmberLens.exe");
    internal bool NewerThan(Version current)=>System.Version.Parse(Version)>new System.Version(current.Major,current.Minor,current.Build);
    internal static UpdateRelease Verify(byte[] data,string key=PublicKey)
    {
        if(data.Length is 0 or >MaxManifest)throw new InvalidDataException();
        var envelope=JsonSerializer.Deserialize<UpdateEnvelope>(data);
        using var verifier=ECDsa.Create();
        verifier.ImportSubjectPublicKeyInfo(Convert.FromBase64String(key),out _);
        if(envelope is not {Payload.Length:>0,Signature.Length:64}||
           !verifier.VerifyData(envelope.Payload,envelope.Signature,HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
            throw new CryptographicException();
        var item=JsonSerializer.Deserialize<UpdateRelease>(envelope.Payload);
        if(item is not {Id:Product,Notes.Length:>0 and <=350,Files.Length:6}||
           !System.Version.TryParse(item.Version,out var v)||v.Build<0||v.Revision!=-1||item.Version!=v.ToString(3)||
           item.Notes.Any(char.IsControl))throw new InvalidDataException();
        var expected=Names(item.Version).ToHashSet(StringComparer.Ordinal);
        foreach(var f in item.Files)
            if(f is not {Bytes:>0 and <=268435456,Sha256.Length:64}||!f.Sha256.All(char.IsAsciiHexDigit)||!expected.Remove(f.Name))
                throw new InvalidDataException();
        return item;
    }
}
