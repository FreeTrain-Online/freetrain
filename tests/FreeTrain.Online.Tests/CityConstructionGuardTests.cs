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
public class CityConstructionGuardTests(ITestOutputHelper output)
{
    static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    // P7-29 seeded trace milestones (catalog fixed/variable completions,
    // the development site and its completion, rotation and horizon).
    static readonly string[] Milestones =
    [
        "constructed 480 8a73ef146c04fd15db70c348af617677059c4082bb4459e72b90681aa63a1591",
        "fixed-complete 2302 f5c5ce27559c7073f7ed0bd62ebf86ec87de6a19dcc3f8c9eb05381b70eba6ae",
        "variable-complete 3631 023744815f5362a418d00d66bb4b3ce00d3c8e9eb9a372fa775e043bf9df6263",
        "rotation 8640 3e40002b8f75a1f94d4125c0dbdfc43cd762c082436b6bd3958cebae1402e588",
        "site 13200 e82fc58c9bc6a68f0e96c68797a48a4fe1beb34d42f411ef2dbea79854dc1b36",
        "completed 13857 82c53e563708136d51bebbcff426c56a84ab02d297ccf076671754863e09637e",
        "horizon 14640 9335279ba16122d812487d59c2fac159385c19152470615c673f18be93840aba",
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
        "constructed 527 2d4ba75bd238381b9cb48e4252715dd844f35d85a7a357f4c53e6ec75ac98469",
        "constructed 540 dbd4f96f17a99643ca5c49d71c68e98f8bb8c82c75f28061617843b433947359",
        "constructed 561 7070ec3c90899e66df5e0108e5c3ba9b87baf5923b09b3267ffcd7b8c2aaf240",
        "constructed 566 79cb0b5a214e18b7963f8313dd6aa39ea1a35cc35f374f5c0fa655ec1c7bab0f",
        "constructed 594 2def9b6662669cd865af6ecaae40bf07d5160c35ebd356ba9f67ae4d36208568",
        "constructed 600 2bb92622e6751eeb1cd756a3f27f09f65e97ab73fa4d63c5a0a368b631072385",
        "constructed 660 9ca00ad4b68662978a816877cf187402338029c20af68a1ecb9afcc7664252c3",
        "constructed 720 fbb5c6368276130f9abbaba167a35abddbfd300de0b3f125c164668880aa0bb5",
        "constructed 780 80becaf03f027e0d99aef799fe1e016c4ec93266bb40cc4cff421ef0242a633c",
        "constructed 840 d0918c1e26332e29e4e5a420c4ee613a0ef36982a459823cb010ab1cb330b98b",
        "constructed 900 afe9ce44a69f7be657b9db4b6ebaa7efe2944cfa6c2704067508b994a098c2af",
        "constructed 960 803c121d3fb4c79a76e564c04688b6f2963117eb9c780304afeb302f16b4545d",
        "constructed 1020 39cdd1eedf976678dcdc83f5124960402dab89dc68936e663595f973f395b147",
        "constructed 1080 c48ea408c2974c57c73ed674d340352b870fb835552361e418cc3194c4b34c46",
        "constructed 1140 67dcb1285b1cdbce21a0997db0009d1564d8f1c33032c73861817359f609289d",
        "constructed 1200 b90b02c7e0d03d13fe560770d43a785e8b2c19f9331eed3143d5f2adb1409633",
        "constructed 1260 58867d81bb30535f038471b629b5a26327ad93eefcd327c2d57463a4e3f02c85",
        "constructed 1320 7d1a487c16448c25eaadf963d9c5c59280a4b673fd63650c5e99b8966acb58e4",
        "constructed 1380 f57ea3a1e83465b28487539fbbe189b415905946fe2140b8691c4fd8153395b0",
        "constructed 1440 4f9136df0f36994218abfc4d44ee0408cc0a4fd2533440c2e368904394ef236f",
        "constructed 1500 5749de260419aa50b1de7ac5a7bf248fce062573fb4b401cad73935daad7ec25",
        "constructed 1560 638dfc21218690bf5e02b58818ebf4735822b4aed78e10853ccf5e65dcb12b96",
        "constructed 1620 951fdb777f2ceb8f0442d872a8a4f1522e0201c6bc000e4898e2b9caecf24659",
        "constructed 1680 894eaabbc5cc6a1b9f3679d686ba6e418ca8c6dd051f3cca2f0b4702e5a4262a",
        "constructed 1740 e669afb91d2d28d9f1fb895b90ce61c2261b844a6177545abf2544c0c34f6a3c",
        "constructed 1800 d0465597a7fc30c240d16e4d4951e8d2bf9e6b34b417a1a2c89e29649e830069",
        "constructed 1860 cfcb5ae67dd90a4e863483d2ec904d498f7195931ece2880ecf5e78b480f775b",
        "constructed 1920 a49ea4075fff8e86ef0ada768239a3c621f6820822a4af517c04c814fb712d66",
        "constructed 1980 9168d8ea719d440d2e320501518d8d796fa6027b18df7c86059ae3f7739ca66c",
        "constructed 2040 34a0c0e139724aedea823fc2fc9501259485415aebc6b4bde6636af227401fa1",
        "constructed 2100 77de04dcef6fd531398b3bdc7bcfbeed4523f0e2767df547b314cd7aea12fcc6",
        "constructed 2160 759b1949038ddfe01ff2a24cdc2e63d662210a92a95ca1ce0ba03c734eb90348",
        "constructed 2220 e3158c38869f13dfed50d27115c5b141b37289853f2ede07c5c11e9895a045ef",
        "constructed 2280 cef8f23df567e2949d001def3594652b5b3f805461027767047ea6e1ad74f5d9",
        "constructed 2340 63a16505abeee7107071cc36cd4bb37ddd9d11af1309ae5500e75ecb5164c275",
        "constructed 2400 967d58298e5eb8801b0cddfaefa021e0723de8469b39bb3c808864300fe53459",
        "constructed 2460 536aed9ec65b386262e2d628b79cb9372eba705f192cb2d18c7913def5e6c9d4",
        "constructed 2520 bcd1bd11c12eb1493d308cb9fdac7de10c3d4fe4e0a748f3813d22b9a366142b",
        "constructed 2580 f9a647c48f21f6b33fec02ca4c9a41160f9ff6e260deb61d8e786af4c98b1b54",
        "constructed 2640 712a37823994dd3b9ff32c814300c2ada4ca376cd8209d41068b96ebc470bac0",
        "constructed 2700 1343040d28ffcff0b8b803b44aee5e0937eecbc87e72bcb847b6641eb9075597",
        "constructed 2760 5344424d42c531895651c6ba7d4dd48cab2b9b0bb3ed2d6a2477208fc23123b1",
        "constructed 2820 4427ce687ea85c11c13c277031f25e821e5a408b8c7b216115dda7d7b160913b",
        "constructed 2880 4f2a36088dd29024beac41dc969b15ded20a5da15bb2013b1a32d236b77803c0",
        "constructed 2940 178bf1a904aa763131937719164be8c4b529e6f5f8cf7f20f40bd6a8a6735eec",
        "constructed 3000 8da1e4ee6bfb31f0934394241036d02539768667445aedbaaaac1a89074c97c2",
        "constructed 3060 e84950740d2b2ec87b6dd934d4ee1357d2f00f20ec4ae7c4462ce045b6aecb36",
        "constructed 3120 7129eed1e341b923e4956dccd361636194aca3027749552b0adf8ab17b577f24",
        "constructed 3180 888d97b4107f2852f5c7ed43ddab77d7ff648486fbddf6ef9f523860a2725fee",
        "constructed 3240 eb0aee9129d33cad82d1f8c3bbe69fe29ba4f6f8027964707eb63bae960208c8",
        "constructed 3300 b55e1e28e1cbc047501839d0dd4a7deb168fc84113069f587d70c3c08b853b88",
        "constructed 3360 d8324c069937a8e585326acfbebe8ea6d5588c257a4c6ec89fc38fac3681d092",
        "constructed 3420 eb5b4050386a690a75011915dade46ccd288cbf52d3bd369dea00ca12a3be6bd",
        "constructed 3480 bcc7b05c962e4944a979a3e78a141d0dd3454b9039c895a6a5e5e70d1808b91a",
        "constructed 3540 bd99e2ea1d238d1d4edd962b5f82a960a1fe17ec3f7e90b8bac41c70f88046b4",
        "constructed 3600 0ed63b199f061ee5f6d9ac33b505a725c7bd7f3d5cc44f4d8103d8eeaf5f12d3",
        "constructed 3631 023744815f5362a418d00d66bb4b3ce00d3c8e9eb9a372fa775e043bf9df6263",
        "constructed 3660 af7ca45f6cd2b26d861b9580eee45d178c6c997438c115a8ec32d58618b66213",
        "site 13251 fdf1a3441dce6c2b9328ffce4f002d81e41317809271e555ae286166ff22ec36",
        "site 13260 e351688cdcab17891394ca67214594529dc172b8e76625085a173613288a8254",
        "site 13287 860326121c18aeff29f71099e14ebf3b69ccd415c6b0c19e300b4b9d2b45791c",
        "site 13299 0ccd1dc5a1eff904056fc5e8d498047ff0d4a8e36c468d6ab12f85b8f650946e",
        "site 13312 7983d3fa9fa563b3bcddac89429aaba7680f0db7f8723d015e59a3054b94d727",
        "site 13320 6a1d50b065ca248aee983c6480dbd8b6b0e34cf2446bcf320d98c2cdfc683f40",
        "site 13331 9538d8110a6f78d0524e35db340bcf9405396d0ae4d0e6a2a3966969eaa6802d",
        "site 13356 3e69f438225b62adbace8f59633949daeb9902f049a5434d89975962f5308d7d",
        "site 13380 f22d7525c7471fa10187d3d571735a3f2a87623a91a22378167c6e0cbe8aaa0b",
        "site 13401 7c9ab35e6445eb0a115c4b7a34e9b540e4d67157c7be1bb58d832190e74a596c",
        "site 13410 112274fbc01471ff5c7abd78728242865c5f8ed532ea6cbf1421daa38d2fc9ae",
        "site 13415 bf925dd78c44df1ae3e134b6b95e19e470e0b775881ebff7717bf6160802a7bd",
        "site 13440 dbe30f673039a12537b0476462e94a51436f1e849a3f55663aa4cb0c4efc975c",
        "site 13460 6b0ba25f91299bc36331ad251fe2e4ca3537fce46c03c53b1b512fa17a1cb99f",
        "site 13477 b9dcbbadcfcd2b0b6d0ca933b95a72f04276798200b1f585d647091279cac641",
        "site 13482 c4f1e6fb827db0dfdd5339bb282e7954850ed2dee5e78622511534a8d0b50301",
        "site 13495 f6feeba8f40eab16d9d2f17977be089b12c2a0cf5c9060482fddeafc0f58ec90",
        "site 13500 098bed04ae436b11a796138d1d0fee0b3e4206f923cfd4fc40bf22b23f33e777",
        "site 13504 70736afe053d28b4919a8e8b73a8a5c1d13c3401ff1e0771ce9aa44f5fb9cadb",
        "site 13548 e1df2273f968066c2175d79370073bfa2cc80de4d77002a4e1b970ac370823ae",
        "site 13560 e7eaaeec8cb7e1e543df1343d0ecac1d15cb26f2ea98e479815c03d9956f2604",
        "site 13582 9eac237adbb8715073e77f6fc946330d3158984941e977b6ef86b961bee70899",
        "site 13583 b73bf1800347c70c0257a06e90162ea1c451398f1043fb28765429461f2633b9",
        "site 13614 5a524db35ff20cf9ee91f18db2de3c23fa105285bdaaf75a9524b8ffe816a3d5",
        "site 13620 40bb4aa913cd6d00a3dd807b86152ce1e06a5e93ebee8405812b6607a857795a",
        "site 13649 acfbfc0580959ee9ab05d1365b5f9ae2d794f87ced354f437270eeb798c80fad",
        "site 13665 7482da75bd039f05c0d40969888876f55bd5ecfec311d98d4f813fd5f5d5a76b",
        "site 13678 7e7204ec5216dafd866299a98f2ea02afcac7818a2e467cd3d711055e8e7d198",
        "site 13680 52ee43082e447c0f93134af7ac08f07e6f37a3a1b4dc47079e9068a1036bcf52",
        "site 13699 2096187c2ae24ff097c4aa2dd35da64850f86403058356bd745dd46e59027e0e",
        "site 13723 5b929f6a215507ee8ae832e91a8ac402d1f94d1c6074464ca96ea96959b4a944",
        "site 13740 5dd358b613458c2941af306af72c538f644b4c95c5174262611cb3c71ff7eb42",
        "site 13744 dd0475d4c684676d06b600e4cf636e8a044cd4416dd0b35dcde8899848ac6125",
        "site 13756 6c86070ebb8ff48882a5327057822692f386d3c6e5e96999f3892daf074e8cc1",
        "site 13800 6ceb0af91f165e5469c00ab6c0c377dd2c9c803770e3b27a141234c811b67f04",
        "site 13804 b5dcca9bcbf4d5a72480e1e91dc5fa7b08b9a319b74d80ed3e967d1c672bdb3e",
        "site 13807 9d402b8897d5a380f94c8c6e93d5142f9a6b84f66be6efc4b478056c19ee12ca",
        "site 13855 d6c1f5cfe64155a88b74d136e07994155082ec39b4cffedc8b74126766351225",
        "site 13857 82c53e563708136d51bebbcff426c56a84ab02d297ccf076671754863e09637e",
        "site 13860 66d28a3544d899b75dd4d6bed79f5b9687052eb9847f20cc9741b29026aff5e5",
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
