using System.Security.Cryptography;

namespace DynamicIsland.Windows.Services.Flow;

/// <summary>Known SHA-256 digests of the pinned upstream Whisper.cpp base models.</summary>
public static class WhisperModelIntegrity
{
    // Pinned ggml files from ggerganov/whisper.cpp, revision 5359861c739e955e79d9a303bcbc70fb988958b1.
    private static readonly Dictionary<string, (long Size, string Digest)> Files = new()
    {
        ["ggml-base-q5_1.bin"] = (59707625L, "422f1ae452ade6f30a004d7e5c6a43195e4433bc370bf23fac9cc591f01a8898"),
        ["ggml-base.bin"] = (147951465L, "60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe"),
        ["ggml-base.en-q5_1.bin"] = (59721011L, "4baf70dd0d7c4247ba2b81fafd9c01005ac77c2f9ef064e00dcf195d0e2fdd2f"),
        ["ggml-base.en.bin"] = (147964211L, "a03779c86df3323075f5e796cb2ce5029f00ec8869eee3fdfb897afe36c6d002"),
        ["ggml-large-v3-q5_0.bin"] = (1081140203L, "d75795ecff3f83b5faa89d1900604ad8c780abd5739fae406de19f23ecd98ad1"),
        ["ggml-large-v3-turbo-q5_0.bin"] = (574041195L, "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2"),
        ["ggml-large-v3-turbo.bin"] = (1624555275L, "1fc70f774d38eb169993ac391eea357ef47c88757ef72ee5943879b7e8e2bc69"),
        ["ggml-large-v3.bin"] = (3095033483L, "64d182b440b98d5203c4f9bd541544d84c605196c4f7b845dfa11fb23594d1e2"),
        ["ggml-medium-q5_0.bin"] = (539212467L, "19fea4b380c3a618ec4723c3eef2eb785ffba0d0538cf43f8f235e7b3b34220f"),
        ["ggml-medium.bin"] = (1533763059L, "6c14d5adee5f86394037b4e4e8b59f1673b6cee10e3cf0b11bbdbee79c156208"),
        ["ggml-medium.en-q5_0.bin"] = (539225533L, "76733e26ad8fe1c7a5bf7531a9d41917b2adc0f20f2e4f5531688a8c6cd88eb0"),
        ["ggml-medium.en.bin"] = (1533774781L, "cc37e93478338ec7700281a7ac30a10128929eb8f427dda2e865faa8f6da4356"),
        ["ggml-small-q5_1.bin"] = (190085487L, "ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb"),
        ["ggml-small.bin"] = (487601967L, "1be3a9b2063867b937e64e2ec7483364a79917e157fa98c5d94b5c1fffea987b"),
        ["ggml-small.en-q5_1.bin"] = (190098681L, "bfdff4894dcb76bbf647d56263ea2a96645423f1669176f4844a1bf8e478ad30"),
        ["ggml-small.en.bin"] = (487614201L, "c6138d6d58ecc8322097e0f987c32f1be8bb0a18532a3f88f734d1bbf9c41e5d"),
        ["ggml-tiny-q5_1.bin"] = (32152673L, "818710568da3ca15689e31a743197b520007872ff9576237bda97bd1b469c3d7"),
        ["ggml-tiny.bin"] = (77691713L, "be07e048e1e599ad46341c8d2a135645097a538221678b7acdd1b1919c6e1b21"),
        ["ggml-tiny.en-q5_1.bin"] = (32166155L, "c77c5766f1cef09b6b7d47f21b546cbddd4157886b3b5d6d4f709e91e66c7c2b"),
        ["ggml-tiny.en.bin"] = (77704715L, "921e4cf8686fdd993dcd081a5da5b6c365bfde1162e72b08d75ac75289920b1f"),
    };

    public static string? ExpectedSha256(string name) => Files.GetValueOrDefault(name).Digest;
    internal static long Size(string name) => Files.GetValueOrDefault(name).Size;

    public static bool Matches(byte[] digest, string? expected) => expected is not null
        && string.Equals(Convert.ToHexString(digest), expected, StringComparison.OrdinalIgnoreCase);

    public static bool CheckFile(string path, string modelName)
    {
        using var file = File.OpenRead(path);
        return Matches(SHA256.HashData(file), ExpectedSha256(modelName));
    }
}
