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
public class CityConstructionGuardTests(ITestOutputHelper output)
{
    static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    // P7-29 seeded trace milestones (catalog fixed/variable completions,
    // the development site and its completion, rotation and horizon).
    static readonly string[] Milestones =
    [
        "constructed 480 b812c0e28271a4bc33a2dffbfa883453e341855ef2c62f714f14e9fdeb719748",
        "fixed-complete 2302 6e3326b8d1cb2b9013dedb16c817d04884271e38fd87243cab72c395df47c1f6",
        "variable-complete 3631 d6bed735f85daec81fefe558bc97064dfe0bf4c7b2b0b7fd1c180f95543320bf",
        "rotation 8640 ff67df259a1b17332e3550d8a31035e74b17452acb68e5aa15ab1c9e613bf082",
        "site 13200 a2132ce5d01e1f2b99dadab73513c28063c25b47ee1acfb83fef468a0d4e9d6b",
        "completed 13857 6a90ea6f2ceaead9c4afe88d27a477031e590d07aa8d88b715ff5aa224942af7",
        "horizon 14640 d58e29f7ef64c0a7405edeb8b84bfeb60fd6b8a42d5c9ec0e0f30fd8f9300bb8",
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
        "constructed 527 4cc79aae744887842776845d160ac6fca64721a89756482a4900f4911b3370bd",
        "constructed 540 caa4c8d23d66522a07cab6b2ee0452251f0db4813742ad376a4a12644e26d71d",
        "constructed 561 3d0db47832716dadb9f087213a9591e05876795bbf3a99d834711c4eeb85c4cc",
        "constructed 566 119f91ea291dc7862154b5de16736e0fda90a6e6459771fb5f031024fabf10b0",
        "constructed 594 49266c13cb434fba695d6adcc18fd43383c5219e65d6f32e3996351ad0dd9bb5",
        "constructed 600 f2eac150e64d25625dd4974e56de033298e2ffd8e6f4c32d5103ac3699261717",
        "constructed 660 399bd11200b0e869536ed715dfefdf322dd2dd50ca56076cb9d0e66e958ef8fb",
        "constructed 720 397aa37c433d8dd5f29236301c6ef2370c5d53795a5c342e7b5ff062e1949e94",
        "constructed 780 8ad2585323255ac4beda34d031d7f1ce501f65e6daf70c2f85f1b4373c4e3cf4",
        "constructed 840 78c2158c8c390af7aa348271a77f091e52aa700649b1999e5e0f9d04bee1cfaf",
        "constructed 900 2f47311e36652c535e83070bec75fdb88b8b5cd4e334dc89426dd3a93ad9cea6",
        "constructed 960 9050ecdf389c0d764c40564236626784cd5bc0d9befe7e9364696bea06facc71",
        "constructed 1020 4e3b98891d2b0ab154fc356dbaed1045d84a842844e7d7516d878a648c963b9f",
        "constructed 1080 cee073d1ac44f69f7abc684a1fd3d24392945879574b9ca3eff7a2187dc5956e",
        "constructed 1140 13ec491dfa25e45c847f46c7e9d70344d4351c6c8835f9ecfb714bf4fef07c1c",
        "constructed 1200 b11eaa889250df2af1c20731f016d90bf2fb8e943e20ad1cfbc44525161bfd50",
        "constructed 1260 5a982ae89334836fe602f71aac9519228ad81c1aa407dbfe55da9c78fe4586fd",
        "constructed 1320 1a576968f5a50b7fd1921432fc3f730fbfedb7babf53826860d46760e23e7db7",
        "constructed 1380 e813df4c3a1db59f173f8c8f4cd958d63b4e370a09ece9362b9f82fbb1964702",
        "constructed 1440 7173c366a87d7834c356a133f38c4e334fcefe0cc75f29c06ec5739c31271258",
        "constructed 1500 076567e5f5b3cc95bdada3e5df6a27acdd041ef1e20cdca9560cb245c1963224",
        "constructed 1560 a8f3c7bfb984a0bb8c814f66101a7a80d7f1acba2c9a5771df028fc7710909af",
        "constructed 1620 4737864a0fd6d77e5dbc517380a50ba7f6a4de127d17021bdf80db77d7d293a3",
        "constructed 1680 0dd99bc783a9299a199b0645c2585bdf794781f53ddce25c4eea11409c13a354",
        "constructed 1740 b4a2934bfc8d903a0f6048e4c96a7e62053e51e39c55b7a2c8cd21fe0d5d2535",
        "constructed 1800 d9b47be2e7c0caf14cd3e26f269553c426a4b95a162c97b54d5a2763dd012efd",
        "constructed 1860 0fc8d742cdcd84fa14ccf6c88a1d55cd11a6e2bf202849babd4a02ef5a72ec86",
        "constructed 1920 69a3951b0bdd471de81710877feb4b2c1a10095a3d3180f5d1d7a5bf8de33743",
        "constructed 1980 873d3f941ed8bedb4bc7ed832e80bb11f4f1153a4ee5116325a5d18a39683a13",
        "constructed 2040 f5872f8f675d9120887b3b00e0623ccc09630bc29369f3373d27073b83465086",
        "constructed 2100 47c7ff0ad6c72d00cec1a7c15837630947a68d9dc8c3b414ab60a37602c08021",
        "constructed 2160 d705420c0851b85f5f3ef4958252049d8b70e31d275c55217ccaa94508b7edc0",
        "constructed 2220 2c48210c70943fbd00f460d7bfe564cd24a07e3e848c0a463248fbf26730903e",
        "constructed 2280 42548dd35e9929f208f7d40d1fea6249df0d88f7186e4f1f967571607a5b4ce0",
        "constructed 2340 6234647fa4538ee3fa4eae4deeb633401bb54dfe1a8c45f6da0638acc8f398fd",
        "constructed 2400 951ea7113dddc480bb5fb9515104b46d90b44757e2a5d00abb78bc3ce35499ac",
        "constructed 2460 6ea9b310d18d017a33226f1dd6cde4c2371525e4ea9220d07536c2c354c75e95",
        "constructed 2520 6e505119637da78a4bcfbee7f2ee1092b55cbb784f8ebef63fd7e790f3e2184c",
        "constructed 2580 d6339c370e3228a67590c2895e171aba81ef181e0e5b6f164184fc069636aa15",
        "constructed 2640 06d3765e676edc484d570ab5148e9ae5078c6b5f381af021c59ff6c129a1fc5c",
        "constructed 2700 e2bbbaabc94ccb400686e99a8ec4e62554b2c02d220a4e63452012ba049543ec",
        "constructed 2760 b0a10b8dfe53100b2875b8d01476a090e883774ffd489f90c884780e9e496a60",
        "constructed 2820 c343b1661aee2866938a9d64aea30171dad6466d06bad4db880a9772eb223797",
        "constructed 2880 d0c53e36af6e3100eb404d49411f3a3b7153f4f372a6b91d2cd75fb25d6540ab",
        "constructed 2940 a9818c1acf77ba0d6d5018f792bae5036dcea78eb9d49b2b321d6658aa148c51",
        "constructed 3000 36b8d85a24dc90a7b2448fec5ac4150a1d76a3d6abb79af157cdac826e721712",
        "constructed 3060 1ac4bb16cac4f7bc4a1478ec28fc7520f477be11c4a75364ce4ba2456dc1b9c6",
        "constructed 3120 c91973602a234b96593fc6aa212e7b5d1e35ab81a8bc13b3bd85e88fd21e53ed",
        "constructed 3180 8d6f49e62da2afba867098fa16b76cc668319ec06c5bf77f02f3bb93694cde34",
        "constructed 3240 7b523b2f63bd792c17b25576c7371b2b3714d6f540cd4a89e0bb9c0346a98bac",
        "constructed 3300 f1bb9a0ef9b73084bafb7e19e865050a0d1bf16ff2e5937f4f1d14bd9c25588e",
        "constructed 3360 033b3a7a0c6dcf83d82e7e7c472e6ce833dfa1e6a19d27f531255af33aa3b746",
        "constructed 3420 5318d4663e24ad426f25b2e2f0c4ef29dc700d928e1bafa2fcbd092b5c42328b",
        "constructed 3480 67450fe16e164f36d5a5889e7217ba56059aa8df665ad7e5b5e195b2a552fe45",
        "constructed 3540 71a53f58387a8527a08f74f032ba46361563f9030a371d472e85d19ca8e9f1c8",
        "constructed 3600 2482fcd3b1801a8f20d977abde7fcfcdccba298795e50926e18f7fb57369571d",
        "constructed 3631 d6bed735f85daec81fefe558bc97064dfe0bf4c7b2b0b7fd1c180f95543320bf",
        "constructed 3660 b22e644fd929eb381857419f573cd36ba178f0158b23f8d6bc51e82e410b4453",
        "site 13251 d2fb88374eb209a0a78fc8d350598517647b023330cd6d4bfdb1cff24d4fade5",
        "site 13260 b015f347c81a8c8940aab152da7e433e06fc0686112d1d3b7a1198be0c6b7930",
        "site 13287 c9fcf7938e33133ecddf9be67497208d205c7a39f7a5c79d105e421bb097dfcf",
        "site 13299 0ad661f2cc9db9f51ba97f5e0e5429c282331e7dc6fb5558e64bd8a40c792f97",
        "site 13312 2e504c65cde36841c5f612f0292d0700edb038b13ddd214b63bbc2e2b4ec0b41",
        "site 13320 86eed8dcabb43cc74298ec69ee7c3ab9d4db249bb234c12f2e2e32ad2cce3a35",
        "site 13331 b6a5c120751443ae5b3a414b820353191b90c2b6d716286a8d026c037e0ca331",
        "site 13356 6c130aab1ebeae04917564992dc9197280fb8d88442e7dad15ac744a0a3b2e0d",
        "site 13380 0ad25f9c7b19272b2151b69088ac775e6083322672e567d8d7cb65f5597447c2",
        "site 13401 1d836aa2e9886b226cbbf43a46e8ced194f4b44e222f78a6954dbeab409bee26",
        "site 13410 a1e11a6543bb8c8e3c32a8a5b1b84dee3c848ce9680f9d54e3e7ff554b18e7cb",
        "site 13415 02f26518b6b2771b31b11e5fc1bcb4d8ada0714c27f883bb57bebf89245fdcf1",
        "site 13440 4b0461684c19ebba8ddd0e58c31dd713f2ef0b33c31c34b65a70798880bd9953",
        "site 13460 a9384a5f23b76aad963ad19de12e901ff3ab3b4077e006074debead9e5d9765d",
        "site 13477 669ff732bf38d115c3c741320b1112489d672b92abbf79313fef48a8c3442d32",
        "site 13482 67f2626827e08f84a52ff24d5b200cd6338c8239e9332171e45ffcf02d22d8fb",
        "site 13495 6336463abe03acb54bb11596e6a2184e6ce2132dfd32031c0a95d0a7080d25cb",
        "site 13500 36ad71d46da36a7f0b570fdda6c2bddd5419a483c442e2a67919641e145bc10a",
        "site 13504 5dbac5ca8f8b0e2b0ba0d35089f0f252a120d0438d84407c9815a59fcc4a5507",
        "site 13548 7d377faaa065c965837fc00debc71ddf43d106ba6bf29f06a20420d53db842af",
        "site 13560 70273bb76a64b0babd45015d3c87c32142d40b11dafad8265e30b123becc5382",
        "site 13582 cc83368ae3478d6c8989f945d8983d659a852dd27cb8b616cfc21761dbb44258",
        "site 13583 8846ce1846f19beab7a0c3209d9c9209d118d44696f64e14ad34bdabf7dcd010",
        "site 13614 9cff0aee2dffb5130c9d83e83a702b51df43e0437289ee1e3a31813e9e380aa7",
        "site 13620 b400500502a2eb92c367e116d55d1d1c571cd7e9aeb58609b0c47ae7965b6b5b",
        "site 13649 87e7341229f77696aeba85b347b84a464552f2ac11c1e5b18c599865e32dd774",
        "site 13665 c111989fdd1e1c66048a724a64cc9a0936e91175014c9b1c476d194b3fb00727",
        "site 13678 d5e893265d859fa59b116113e84ef85b756136a1dfbfe77ec2596d6840a96b84",
        "site 13680 ddf15fe6988edfc1e38f4141859048b06115137c39c4662f89ff2ce0f2820b30",
        "site 13699 7234d7bafa73a96c05dd6ea50edf4ce2d0fb93ef4c016467cfbb2e876d9f8c81",
        "site 13723 658655513e4d37d6d13f18a55db513b2d64e34d61ae446d615199c3b00487280",
        "site 13740 510df1193fb933625d1e2e15025450a08d86d417a6ba658367a31dab4561063f",
        "site 13744 15efc6f2295c084f7a69ba97185c480e0b47eea9aafacee4113cac18c109fc82",
        "site 13756 2adeb1eac781acddd2966b044452748b0e2ab05718df9c3de121701771ebe337",
        "site 13800 4c09bb88c9f0c2623cc747536d43f8fa3f95f8d95e633acde449105c4676f545",
        "site 13804 8a1062b207781c58a6bde6bfa5c9705bf296271216e9a2687fd62b2a59771ca7",
        "site 13807 93cab5f2755a51a3ba9b197b98a43f8509003b3152316c85426e2f2e44c6de20",
        "site 13855 3fbbe7a701eb1c55112923c1a61204ccbe0db1100faacc171fff7538f458f000",
        "site 13857 6a90ea6f2ceaead9c4afe88d27a477031e590d07aa8d88b715ff5aa224942af7",
        "site 13860 2db51404d71933e38fb653bc194d23ff37eb3b2c2f1e0920de4ad2b04c87323d",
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
