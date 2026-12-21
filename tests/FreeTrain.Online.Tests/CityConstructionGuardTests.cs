using System.Security.Cryptography;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;
using Xunit;
using Xunit.Abstractions;
using M = FreeTrain.Online.Tests.MixedCityScenarioTests;

namespace FreeTrain.Online.Tests;

// City construction performance guard: canonical save bytes are pinned at
// fixed minutes. The values were generated with the code before the
// construction-callback/placement optimizations; those optimizations must not
// change one byte (random draws, callback order, registrations, revisions,
// account entries, listener order, allocator). The P7-32 small build's wave and
// accepted minutes are pinned in CityCapacityTests.
// P8-03 re-pinned every hash for the Save12 format only: rewriting saveVersion
// back to 11 (and, once a journal baseline exists, dropping the all-zero fifth
// genre history) reproduced every previous value exactly.
// P8-05 re-pinned them for Save13 only (every previous hash was reproduced
// exactly with saveVersion rewritten to 12; worlds without economy are unchanged).
// P8-13 re-pinned them for the bundled catalog identity only: the stock market data
// changed the catalog hash every save names, and substituting the previous hash
// before hashing reproduced every previous value exactly.
// P8-14 re-pinned them for the stock market that every bundled mixed world now
// opens on its first minute (ECON-D037): with the opening disabled in a disposable
// diagnostic copy, every previous value was reproduced exactly; the saves differ
// only by the market, its two callbacks, the shifted registrations and revisions
// and the stock streams.
// P8-16 re-pinned them for Save14 only: with saveVersion rewritten to 13 and
// the stock news log removed (and an empty log restored on reopen) in a
// disposable diagnostic copy of SaveCodec, every previous value was reproduced
// exactly; the news log changes no other state.
// The milestones and continuation branch were re-pinned for a catalog-identity-only change (the
// road-car plugin's title, author and comment, 16 December 2026): with the
// previous catalog identity reported in a disposable diagnostic copy, every
// previous value was reproduced exactly.
public class CityConstructionGuardTests(ITestOutputHelper output)
{
    static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    // P7-29 seeded trace milestones (catalog fixed/variable completions,
    // the development site and its completion, rotation and horizon).
    static readonly string[] Milestones =
    [
        "constructed 480 1506fd83c0be11fdc419bb2e04a6f23acda8969277f5c6585fb37167ac24e9a1",
        "fixed-complete 2302 d6f7356a55eec3ba04a1be6147951fdf7dc8dec5fedcebe217def86345c4ff07",
        "variable-complete 3631 23e8b4084f3cac167965bea17c1364a637c84bb25767c512dc1b99ba5188384b",
        "rotation 8640 08775c39b038b1938eb0ca4f72b93b52c820f498067d5406bcabd05be7af85d3",
        "site 13200 a13f71328da852067ebd1557e38cf1e9f57d498a6f11f69bfe92d738e80727c0",
        "completed 13857 e5bc391ebbf4f6a00c6951403941f42447d79b1f7aba33605760dd246e096b22",
        "horizon 14640 8e30a568758f6c5c4f9cd95026ba6f82521d2946a1466af6de2d3f083fc7a6a4",
    ];

    [Fact]
    public async Task P7_29_trace_milestones_keep_their_canonical_save_bytes()
    {
        var trace = await M.Traced.Value;
        var actual = trace.Milestones.Select(m => $"{m.Name} {m.Minute} {Hash(m.Save)}").ToArray();
        foreach (var line in actual) output.WriteLine(line);
        Assert.Equal(Milestones, actual);
    }

    // P7-31-style continuation branch: reopen the constructed city and run the
    // catalog construction phase minute by minute, then reopen at the
    // development site and run through its completion. Hourly, every
    // construction-callback minute of the first two working hours, and the
    // completion minutes are pinned.
    static readonly string[] Branch =
    [
        "constructed 527 d9ac1351bd56f0e2a68b0ec49ed7e427e3f4001e1d21c82f07dd52615e7245c8",
        "constructed 540 278f47beb2be82e9e465f2737a88092be27c509121c2e0697bec05ffe0ecbd40",
        "constructed 561 a60ac7f46cc7a1e2ea5ffcf2234d44abec6fc5c5af74f601a7403eeeff63f92f",
        "constructed 566 a58116564be9ddf82c0eea4cf64d42e8b53a465da5f4d64a7d640e29543e2fd5",
        "constructed 594 ee6bcc23fb9a81523dc7235bb70fc7cd12ec6b26466d984ef544e3fc84b4b280",
        "constructed 600 5aadbe7c4f791ee6725fc3606e477946494a8b53330a987b57d55f8e8067b60c",
        "constructed 660 7ed2688bbefef4f4336a3ec24b6ea82ab7104eba03f15292d489508b4a7299f8",
        "constructed 720 0a96c53c51c654b9ab9a3a02868fc2b356662f68cb748b6b592c46429471bee4",
        "constructed 780 d428b51a6fd3ff7a139fbb24d4c7d3a59849bdb067628002aede00b6639e3e11",
        "constructed 840 ffade1be5949f795a4a0bdbb6a829243331b036600ceeda610e5e4436bc86bc8",
        "constructed 900 d246d87e7b259d18344f3b126ae3c1c72659345033955d03fd3bd05582932045",
        "constructed 960 d2377e1ccf54afeb00402f469abef2e5fc9d208070910ef850e24fae619e8644",
        "constructed 1020 5726ca689f46e6b21a590874d2adfdf449e69c596e76eb97eb7eed16d9635f4c",
        "constructed 1080 32283947d80c0c6d70bb9c6bf7042dedfa02b8ef7676cade4c22722a6ac319ad",
        "constructed 1140 a69f9ec266d8d19eb1c0820099a4b0361efef268ba2a4f43d81537015579cb85",
        "constructed 1200 ec111568146e66b35e4116e1dd73ab236d7f7e88611a37d4021b34419ff9e8bd",
        "constructed 1260 2d1b608a207a348c6fc83efb72218676169ff36020ecb6424c771d92d7c7987b",
        "constructed 1320 50851972eab248842565514aa378bb712b13d561cafe7d5e1cff167d8ea476ea",
        "constructed 1380 a5753f368361ba933b49843eaed615c93a6fd873d4de2d095ce815a26d1a9b92",
        "constructed 1440 7784d2da22f2a9f332465ee0c906f8bb9afae0e5b9307217c50300296c476d7f",
        "constructed 1500 383da540814619240de467987123a4e7fa164313c711e2e2f6e1b55caeba6950",
        "constructed 1560 c0a5588775e3f65893d07676e95c28c9081ec418eab9341a4b297156c79244fc",
        "constructed 1620 75946593f0aea4e1526f36608bf38e12d7b623a535d9e951dd40ffacfbcfdfbe",
        "constructed 1680 bd0863e184e29e081102a72951a6d3c5d53d03e483771c9fc34e1c7541db0dd2",
        "constructed 1740 78cec38f1e44af5ee21f3ab837cb64aad69b69f2c1c39bee6b4055cfbfb97082",
        "constructed 1800 cab157e27d998f8e1add8328044ea956a484809496709ffe90ec88fb2ed8a37d",
        "constructed 1860 ba6f0e3580271825a38219a1b5fb978881e0a0d29b7ed41890bb1e149907ab04",
        "constructed 1920 0c02a904b4d216762c623ee51cb93f78cc5a85a75d1b9c45d029c1c94c72e4a1",
        "constructed 1980 2c0d8e7fba9839a052a5c6812b3ae2a2230d89156f5093e2d5d6f134204cd56e",
        "constructed 2040 b031c33adcb6da0a81e3acc6f1a2eddbcc253b2ab04feb00476cdbd4d8e22782",
        "constructed 2100 5aca0c8d0e47ddff66a7d5e393d86b222e2dc78dc91df930c8c26a7298c516d2",
        "constructed 2160 671023f49741030bcfceeb178820b5a241a745314f71cf6a137678721b0f3aa6",
        "constructed 2220 e87ba6002b80a18ae4e83dd00a3a24e256327282934c7fca0fe7ca7dcbd48f8f",
        "constructed 2280 1d799cc30945a65d80b72c64291a15f12c2bc9cf0fc6d212571c4d23a21207c5",
        "constructed 2340 3ebeb648428af3aa4bac4a4818df35673cacd2f1674dd1faf0adb7096af338db",
        "constructed 2400 232e38993a90d883b3c52da8879e97a2b23cbacaf5f47d2be02eded5017a0ff9",
        "constructed 2460 2036844c9bed87c34fd434c5db5192df0c42199c1942da85c9ff291df17e3788",
        "constructed 2520 d317652696d6c3895cd74a465ec04cea08bde9d1f005259f39e77a86e56d3a2e",
        "constructed 2580 eac3057065d6a6c47f4c630f5c566580fabe804f0eba3b8db9953258b7e1d645",
        "constructed 2640 883ab0f27c79b0a1d0e8fed99823293bdcf9634a2c393a41981082f7b1698195",
        "constructed 2700 6b49c403848644c2f2434480e5db898222243117dfea50eab9665f11c7662181",
        "constructed 2760 39c9de31ae2e1738837b5c1df5c984705e12503ed72787357d6fbabbd5cbd5ba",
        "constructed 2820 7b902cd256d1600c5f11a30e33c50ad3fd0d2daf0875d19a073ea61b02f3d96a",
        "constructed 2880 2dd18112fdbb6bc2ad45d6bf4ba2abe8732ac6d3caef792a5f312942d8491388",
        "constructed 2940 736bf3c91f181212056309af47632c1e18b8184bcae93ad1009f0096859765d8",
        "constructed 3000 0a32e9d996e9e2f36bcab2de071a7973cede35baa70eb0f8f8aaaa323ed9b7c4",
        "constructed 3060 d7e6aaf195567f658ba44fdf96e4ae4054a73e6e5d38187ffb16ab69315447aa",
        "constructed 3120 e792600b3942c422a7b14a37c6f939a44bccaf3b9157f80087ed2f8e5851c7cc",
        "constructed 3180 77d308956e64cee2354b3ad1fda432e60a625cbbf89d3a2c9505b475a8db16b2",
        "constructed 3240 7cc9ab50a36a646d3db1cdffc72bc03595c355e3499b2b6948c86f2e3789394b",
        "constructed 3300 1b8ae766fd1726909d5b393bb918b26a857950b6952c76a8eface0d160ca56c8",
        "constructed 3360 3f329ea984a21c497e002ffaba78a91829f1d722fb7c9e2981bf7eac4001ad62",
        "constructed 3420 5b80fb24c3777a6dd45a6ca822f259f7c29f01aee39de55da9cf668f7be955b5",
        "constructed 3480 d4758d5f71c53d564770b91878de13aedd1a487031bb509090ac336600469b18",
        "constructed 3540 9792f939b6537b43d0a7d98e2c53bb7f4cda3d624a0a15acc417afe0d6653550",
        "constructed 3600 d86ded44e26e25719ebd584bc171ab8d715d610f74865fe9af8cb997073bb8db",
        "constructed 3631 23e8b4084f3cac167965bea17c1364a637c84bb25767c512dc1b99ba5188384b",
        "constructed 3660 37d35509a1d9d9fa66ec2ccae49c3371b88e4e02db3d037686bb4eff92b79f26",
        "site 13251 cc080133e2274821faeadce47b78f42d9506aa1e0ca5523987983d23da80b458",
        "site 13260 00554b342588f79eb6d714f2902064dfd54f0583a838affce3c0f56f6baf4912",
        "site 13287 bd60b9d74ebe1006fda1cff2b31a69eeadcde923d33c09d089df57a0c2206c20",
        "site 13299 168ae8e0654f5d7fd61e433535ca15efe2b8e381c1b99b9b0956e1cd2b826327",
        "site 13312 d3a7cd663985bffffbe82230e22ee6019911d277930bf602baa0177b1318e763",
        "site 13320 fcee6aff7b3123a84af98ee2128b89b3c406306a91a290092bf3aa74eb1d94e8",
        "site 13331 1c13f7272d06b7d672a073d5a3e252f0259741de4a41776227ccd135bda39a1a",
        "site 13356 3413f46a34a7cbfb88db3d54f72fc2b791254922dfde328a014bf0745016ae56",
        "site 13380 b0557cb25eaea3449cf7b8daf17c2c1144fb6879bcf96017f72ec110dc1bb646",
        "site 13401 491e1129a661ab638fa5beca0dbc2383cb4d18a57b9b260971edd69bdc04c359",
        "site 13410 283020850b969675b71bbb186060e3da6cfb9028945379d5b4d7f45a404a7d8a",
        "site 13415 d97ca5821b1f7730e65ccff96107960b85cd9d312a541302cfe6f4fed5561168",
        "site 13440 cbb222ac0f0a99c0f8f1514eee34e653b4205d8232e67511d018995f5372954f",
        "site 13460 de5f1f10665da9f9df6e728a8aa63c86e0f449de49466ca3927a64e351aed93c",
        "site 13477 ecda3613e43eef23532e31e81b09840f7f628b9c944e9bf26159a58a8a8ec956",
        "site 13482 9dedce527731d63c48c9a907a6075b23d51cd05b484b9b6fbf3b55e9bbac0b92",
        "site 13495 32e6e8b8b0d0037aec9b44e81b31b6f9018d9a625c16b045fd50e69a90dc51af",
        "site 13500 8b4bf54fe7e99fa772b04ee7ba52ef5ec45c32679729d037c358221f1298de6b",
        "site 13504 b42c68a023c6018c85bdccba1483ebc1ed7d065d8c7cbd1ad94e1b68fdbea74e",
        "site 13548 1233b269a881e22a999187ece3c22f70dc96d21c30de1ef2dbb1ff80a9e04fe3",
        "site 13560 3fcb23be26592b9883c5414b8fea158e30654b1b82eb77f9a6e3226799e03a8c",
        "site 13582 61f9d5f4f921c6cd62bcd98327e4be82e1b955b96c1af00d9f18646d2eaf92c7",
        "site 13583 2cc4fed269c2e8ce7cf9355c36392c914163fd3aa81db2c43d42847bbe3dd6de",
        "site 13614 aea832ef8a43a4ceb79845d036488336f15597232893136c736d6435ed32703d",
        "site 13620 10b36d24e356fb576554f9967e989319c2be00ef54f2e7cf843f250d7079332a",
        "site 13649 14889b3c7d86ce0798c81d9cfec8334c83a5ebd734fb4d0d281a729641f43286",
        "site 13665 18a7d7e15f53db8a3060fe24c9fa0d9db3b69724024aa87b1326b5c911882a9b",
        "site 13678 32ca0dd37b42e9c247a4c47cacfdcf814176e5f536974e3ebcaec99a8c8b923a",
        "site 13680 72abe671b5a2889a35245e72f34cf6b7ed6612ee05938ed9cc4dcb075a3bf0c5",
        "site 13699 ed0f29b1f643cbd8b9bb5846db3f9bbc57c47acf657a4998f5cfb95e6f3a43be",
        "site 13723 189181ef2f1ef1bc5e9f3bbe7b9f5b843706c193fa6c693929db74ff7b9093b1",
        "site 13740 63daecb72f6cd32f4867353f1f7bf796ccc4200df121a2372a50ce7e943a2f0b",
        "site 13744 f91a6107cc805942d128014ce3d2b7c8d9eef89bf8ff72ac3dcbde4122931b12",
        "site 13756 5cb2cbc2c6467e8ddd0d5a7e6f834302537745837d66c3a5c0cb7d5e0a9b20fb",
        "site 13800 fbe665edf49d2e6ab038a02a76147bc45e5e50056b11a0df0aab9caa45a25e8b",
        "site 13804 cbc8d5dd1c171eb5cadc583df821406c23f077262a5c33a61a8161d55bc92e40",
        "site 13807 bdd82aa0c2bfdf9caa6240230e0c0f6365fc32530150b1252e0770c531509687",
        "site 13855 a0e0ac16ee83098afed2eb760e4d6f1ed179fcf6bbd8232b8ff1aba4f286bdd9",
        "site 13857 e5bc391ebbf4f6a00c6951403941f42447d79b1f7aba33605760dd246e096b22",
        "site 13860 afa6c736689f7e0ce8cf92e4e34f2df31d603e534f32dca1b1219404370533e5",
    ];

    [Fact]
    public async Task Construction_continuation_branch_keeps_its_canonical_save_bytes()
    {
        var trace = await M.Traced.Value;
        var actual = new List<string>();
        void Run(string name, long until, Func<MixedSessionState, long, bool> pin)
        {
            var milestone = trace.Milestones.Single(m => m.Name == name);
            var s = M.Open(milestone.Save);
            while (s.Clock.Time.AbsoluteMinute < until)
            {
                var minute = s.Clock.Time.AbsoluteMinute + 1;
                var construction = s.Clock.Capture().Pending.Any(a => a.DueMinute == minute && CityHandlers.IsConstruction(a.HandlerId));
                s.AdvanceOneMinute();
                if (minute % 60 == 0 || construction && pin(s, minute)) actual.Add($"{name} {minute} {Hash(SaveCodec.Write(s))}");
            }
            var bytes = SaveCodec.Write(s);
            Assert.Equal(bytes, SaveCodec.Write(M.Open(bytes)));
        }
        var fixedComplete = trace.Milestones.Single(m => m.Name == "variable-complete").Minute;
        Run("constructed", fixedComplete + 60, (_, minute) => minute < 480 + 120 || minute >= fixedComplete - 60);
        Run("site", M.CompletedMinute + 60, (_, _) => true);
        foreach (var line in actual) output.WriteLine(line);
        Assert.Equal(Branch, actual);
        // The uninterrupted trace's completion milestone is the branch's state.
        Assert.Contains($"site {M.CompletedMinute} {Hash(trace.Milestones.Single(m => m.Name == "completed").Save)}", actual);
    }
}
