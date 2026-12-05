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
public class CityConstructionGuardTests(ITestOutputHelper output)
{
    static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    // P7-29 seeded trace milestones (catalog fixed/variable completions,
    // the development site and its completion, rotation and horizon).
    static readonly string[] Milestones =
    [
        "constructed 480 9af8e57b599d774aa7a8b330128ff34f1cd5aea384cbb087dbd9dc1bd28a4c2e",
        "fixed-complete 2302 633dab4a775a30d93b3089f1ce31da7ccba4316a8dd61402a62e21aaf3e86874",
        "variable-complete 3631 7be54b856579dddfb2cf82b21de76014fd69fc8bd117d7a7e71f78c6ada01a02",
        "rotation 8640 5c050acaa7167d394d49d4045965abb7b7173732511425590852bd962b5da97a",
        "site 13200 e3a91b12256e6756ef23d10af9a6591eac3d47fab9b7e9021deaa1bb61c6e2df",
        "completed 13857 250716ba944654b54482496d3b3b5399c802f71b2c4231c8adcaf1035e72f301",
        "horizon 14640 8db06d63504f49b53071697cf276c805be186a0a876e810f6785e93ab642df48",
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
        "constructed 527 7d3f0703c86c3e0c3abbfa5ed93df5d9852f83d91847d75b54c4f8e82e2a2c59",
        "constructed 540 aa5f620abaa4134d37df8bb0111a617313d7180b84819d0f2244d45cbf22ebf4",
        "constructed 561 f5ba10f25b6bc2630f7432b5ee940e22af8f7150f27081537eca793979083d04",
        "constructed 566 79c7843fb14b15ee79ad99a9b503105185429b0781f00e403f7b2bce891bbd70",
        "constructed 594 6c357d7d2a6ce9d85fbdb6216e01ad93ab276426acc903ea7d745bbe5561467a",
        "constructed 600 af33241f0950637dfa354a412e0eb071fcde415203c35b4b155b85d87c075cca",
        "constructed 660 58daff9ebb694e21d8bfb4e85f672821c6a81d728579119ca9be005704bb2b25",
        "constructed 720 1fb5f551508c42520920f218e3221d25391cb05f55ff169f310819baf801e63a",
        "constructed 780 3d3940344d9a10c93de07b729369d6ce7ec900619a9b2d27d1b3294537d971d5",
        "constructed 840 160a9fad281d7248b4c81c5fbc88c9f04f8d78019a8eba4257f2c6090ee28c92",
        "constructed 900 4d9ef73b62c6665b7e2e422ee4100a7ee97189298199979133632f4622eb6551",
        "constructed 960 4fc4b570d5335a4a14a7dbf3d497542e88f9d904639c153d7d7bf6321e3c04e7",
        "constructed 1020 65f592e32766579fbef4225622309e218f979e03bfbda93d9552c78a72c151eb",
        "constructed 1080 daeb2a24261ac01d9f8b67d7f7483d75b34057a3ae41bba9ca8480a810a3e0b6",
        "constructed 1140 d47a1205edb3d277e0b2464f15780294d6fa5822cde5fcff1aa3818f7bd6149f",
        "constructed 1200 11f42718b542f6d0444454376572921a0e25fc34c7964beaaaf7c8cb4e5a8e91",
        "constructed 1260 ee5bc17d500eaf5a9a3db82e441cc9ac7d4425a2179b6abb3b7467ab5d48baec",
        "constructed 1320 40d4cbd12222d38c28b0093818507c0a928d6d812b4f5705754f106170f08942",
        "constructed 1380 dd00e3c470a9a9a00c458cb57c5b8a2145901a26d14f03e6de397be4b31c503a",
        "constructed 1440 83721dbcc1b39dbd731a81955e6222472c3b8f048f5066c6c7380b6d36a26cd6",
        "constructed 1500 760acb0c0f870ba405d24b7764dae2d41788ea4705ea537587d4b7d3b405c236",
        "constructed 1560 3a2fdd30d5d43293bb2f44d5bcb34123cc5e05078db5a76f6b54197759e81feb",
        "constructed 1620 46db2f7f30a79e01b9a32cdc20df2ebe6062a0403e816ad33f58a196bb2414d9",
        "constructed 1680 afe448d80237d7ec5bcf5e5b1e9e0000994c44fe6075da6d0de25784f1c4a88c",
        "constructed 1740 767cb4d2f93f17233049cc603cfc75064d4c557490d6c14e45145d6bb9438c4b",
        "constructed 1800 eb9ef547a25713b8066c8278b23c68693e9d64559154765dc89f8a7046d57f1c",
        "constructed 1860 0f5426d745f9893e2f02c7d9ad323e73d5eb1b72e1195be4a364a4fb98f08887",
        "constructed 1920 c864dfd6d9e02740e0fab4424d299c9fb14df88a88801fd9244a6d6bacb1309e",
        "constructed 1980 70d7c969544f5d77576a91cdf0658b354259941752ba3e5228a30e5bd85fab3b",
        "constructed 2040 6a23a9c2b7fc571ae0c1456f49d56e25f9ba497296a02a8fb43bb38e6a147655",
        "constructed 2100 29b3dc1078df6be4f0e16d368b37df4234c0f50ecd99b53c2ecfc0ec4fd8d95d",
        "constructed 2160 ad23df8897f01c01a2fd932f0317ce6e5f780c5c92e58135648a22da57a64f22",
        "constructed 2220 3f46f7a67dd3538046d5c760e8a3242efb7e0025fe390336e76059f1d9ea3193",
        "constructed 2280 f6301887201ea2af3844128022b5288e6fd00a4de85f66b2d53751373cdbe50e",
        "constructed 2340 7ec9d368a787918cb08abdd0a5663c3a57ae301b5a60615d1fe639f402d58ff6",
        "constructed 2400 f03ede1f2147811ebc7664c574ee376e522c64d602b1a98710fe513e735e76c5",
        "constructed 2460 669fe1166eb8be7fcd2da065f1b96fbb7aaeceec4f967ab9a23ece846b8a5b83",
        "constructed 2520 044d0865ac9e0de7ebd0b1af13a3be7ee730cdd73851459ebd890d81f03c99b4",
        "constructed 2580 7358cc8f8f967a345e70d1bd6028a066b01e66d34fc218698c977b30ec771c0a",
        "constructed 2640 c8a99f1aef7269e95e35e63caf6eb55d691ff87c837ce4fa18a5044d9c5cf1ce",
        "constructed 2700 680c91181d09011147d90e433351d8805f65853a3b728a591569c5078a8ee4f3",
        "constructed 2760 da5d2320d7a53d4d06fafafdb8b06366fc9ca8639744379bd33bddc2f38585c1",
        "constructed 2820 cca38e45f0c6ec345a2577c42731eb4ec2b070edf35c13be730644b3ed109121",
        "constructed 2880 ccac1edc7d630940d669eb3f08c59c54eee5528b6feeb59b0b4255ace605da31",
        "constructed 2940 70d064d8d3a2173af99b0fd8d2039fa34d586dc0cc32263a1d1379cb31a44aea",
        "constructed 3000 27c7e40a389ae1222b8f2332273c5fc547d4f46e526c2b601a099c52fcfb4a6f",
        "constructed 3060 fe6ee2f587e13122c33a14ad4ac85b07db1f4aba09b6d84925a39a5732f6b461",
        "constructed 3120 2946a63fdb6452c52fce0e28110ea020cef0814679bea8120adbce8c4c874c33",
        "constructed 3180 70b5145e925eaadd40954780d29341d9193a959b797d3c9d8b02a1e6d760fad0",
        "constructed 3240 f77693dd4e8a0548e3297fa26083d15d6d61d353e9e4fc99406882941e293f24",
        "constructed 3300 21942bbca12355cad47a0d723d29164314148c5077d7cd8489c311a3cae5c87c",
        "constructed 3360 03b708c19f47ff55f07e364b4ae6eb775c7ec1fdc0b160c49dab8ad5c2e90b50",
        "constructed 3420 b70c1c8aa4d5bf3f7dcb414bc997ab33c33a6c4f415ad7f9a22506cf1584252b",
        "constructed 3480 f886f90204bab851f5f4bda6c6562dd963e4126caf8fbb982ecdb699f384b3b0",
        "constructed 3540 3ad39461beb4f6c6afda09bb1545a247cc26353b29b879d5f416baf096d7f2bc",
        "constructed 3600 66c4582ac52a87a76649874c7b089e754662494fe7dfe672bff13335d13f1528",
        "constructed 3631 7be54b856579dddfb2cf82b21de76014fd69fc8bd117d7a7e71f78c6ada01a02",
        "constructed 3660 ef8f2e0b20beed68dccd8c381fc20e96e2115245adad5e3b310f7e855b241599",
        "site 13251 7fe183cfa99cb2b1d7c74e2e26ac653b2556e96b8833cd308a9cc7c3228c57d8",
        "site 13260 57311346dc4691b77436c39494577aa76754c1804031ad14e0ebc9a6fa2d51d0",
        "site 13287 c91b17d4cd36a20205b025274fee94a6ae85c3e4a37e7d76e64a1f0fb92b19e9",
        "site 13299 655d3afd4b993d38d1b49f79be0275119857f67cfed699ea7b0a507630fa5a2f",
        "site 13312 c8fee17e4182e4dc4e1b3c8317839d8c5bcc36cb9d740f6e31d48368d9a8fa03",
        "site 13320 b9e28b3a7ba1d9c354c40c07321bfe3666272f3d3927012ab3a0859a3fc9ba7b",
        "site 13331 f7c299ff48922da9da95f36f083aefaa13c160df36e74fda51a16996dd57c494",
        "site 13356 c28bbcf886882b2f3a7fc945854620ba3f74c3e389d242085c2566136540865f",
        "site 13380 0a3972f6bccc6d1463a6639e237f7d49802a265a0eb551ee54c9dd761dde62a7",
        "site 13401 bde82096d168936168e1832a7f7f37a270004fc9adf8311f97b4b374dda12239",
        "site 13410 3924cee60cd7084c342782f87ababc6c8d60c9a56c3ddb70a9aa867f515b8ad2",
        "site 13415 28eba4a487d867a73c97690c433380c00e978ac7f4708a2c8f55f5607581da84",
        "site 13440 9fa48be3018e83cbc1dcfe523a389dd577d644f90b8de3deefc3152d0f2a4429",
        "site 13460 9c6d8ad0ba967b1f2aded83ed19ccba2e0ee325b5cf88c49af5d4e457d7f4ab9",
        "site 13477 6f094287f9a7867b38865db1a47a9e3d979ef34775fa6a20be816f6987b80cca",
        "site 13482 302312140856242f3cc7841b93654cd75b66edeb0a5bf25006e3face8c99fb14",
        "site 13495 ca522f23244490d81e5f4a2bb0391c488fcef3f5f9134cb383283fac597b13d2",
        "site 13500 4e4f17be2431b6df08ecb6922022cf95909f5eb7ac02198748c0ed7a88ff9f85",
        "site 13504 5df22928f07f192e8aac2089c5679bd9f699526eb7b70d1115bf390ccd072127",
        "site 13548 c4a58845ab1fe3ba311adaa61edea2dce9e814be3dea63130624f9f6fa187c98",
        "site 13560 c24e48cf15f4f8018bfcde330b5705660fd99cd57b747a55b6613126a0c62cc6",
        "site 13582 a70263885d3fee22f97bb3f919c87b0fbfd52dee2e3b5c421d66e1a6949796c9",
        "site 13583 117936a14492aee1e6ada4aa425fd43cff71cb9a302f630412ea5dcb002a4f61",
        "site 13614 a0f583bfd6fa5e141035d8efb6ba19f694148af236d49787f6e4ac0d536e4f1f",
        "site 13620 cc0c3dbaad72d21a32cf7460c63159a9a77d8a19878bb55ac374d4cb907a0772",
        "site 13649 f96fa18a053478467c58e539d627cab494f3330edb7e9c474958f916d9772fff",
        "site 13665 905b0185d54b949db59a5a9a7c5d4a33aef1a583762a093c7cc353643da5c888",
        "site 13678 0850853e94ebdaba6957debf57fbf02597a4c6d089db792ba79590a11007c5d9",
        "site 13680 c17fca930bade8af396ea387acdb41fedf250560e4f1eeba571a893bcf85f0e8",
        "site 13699 1d01851576779ee612874a2b884640f68ead3b7d6cf9387622fde96568a75b86",
        "site 13723 2d77f024f8ad97106821af59af548de22afb63bee73e2b87fe85b03f9954178a",
        "site 13740 39b45b88338a511b2307a711087c04adb0c627fc91e5d00e9b09977529b864e6",
        "site 13744 727a04fe06eb6c83af108858f0e3c5211dac417510ac7fe137cce6cca85b3f1f",
        "site 13756 dfb18afa2ab8151873d811e86905672e3a7f420cbf64f57cf0e99526889233ea",
        "site 13800 56da32befd1f1c5eb2d681c14fa7df811845cbabc1a80bed2dd0fb056372fbd4",
        "site 13804 a441e3ebd7208fee89adb8295dc3802c04d1f9fa1b00c503e190ea8e2cbd0ea1",
        "site 13807 b7d8f53936b749c0e5713e3bad87ad4c0cf49a8489b6b344b032a0a801ed4798",
        "site 13855 d7023cab83c7688ade307ec698b6fc66a87c2eac8056035a36b9cd46db745568",
        "site 13857 250716ba944654b54482496d3b3b5399c802f71b2c4231c8adcaf1035e72f301",
        "site 13860 482e6aa8e388a9dd7f7dcad312d1840ac3f1f758c5168bbf791ebce72a0c1072",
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
