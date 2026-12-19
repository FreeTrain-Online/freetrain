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
        "constructed 480 21f702a1ba9facbc8c031b028c2de3d436c08e464bd261f720387a98f12a68ab",
        "fixed-complete 2302 cf28621bd3189f3a93eb9c087079206b030240ec34002fb91601553fc6eefa5b",
        "variable-complete 3631 ecc45541a13e1e1990c22d625563cd25b7f2d1fd1851e675f10f7f7649c5bbc5",
        "rotation 8640 c69df8cb3dedc1c03dcd1103725bc0ad6e0a06ac3223fd680ea7e90ef5f9d752",
        "site 13200 426e00f3b7a673b84103673f3fc6a14141987e36b604b2a55774d3d10351f949",
        "completed 13857 71a682f6d92de68aaca1f0e4fcb9c4bd6fdb696f5996d0efd875e33f4d70cc6c",
        "horizon 14640 c1ba4f7a80292ff1e920babdb78300c026ee09c396ad6d9a715f6a629bf7125f",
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
        "constructed 527 cc2249ab6c5393028f203b5df6335ac45994b933c0864efdcf8f77d9496c5a28",
        "constructed 540 b1fcf59cbb2b2e7c52f5559434a7610020136d0863e8e5f9289998db9094a6a9",
        "constructed 561 f7fa4de1500c27d97f4864dd92e1d0a8c19eed175ed3fae120992ce48e7a7f30",
        "constructed 566 583d5a3c31ad2f5419a00d31822efb7bc5176cd29c21d8f3e48d6411f894131e",
        "constructed 594 2027ce7b266586fbd3b9e3f88e7f7154d20226bd2ed0b8dc93fb72e0191daea4",
        "constructed 600 5a7d3e6ed32a4c9b01442f59d3f65badfc021fef463bdea0500dbd651ef03c17",
        "constructed 660 ea01e10b526104886526b78bb032626463b32f8ae40d62ca2063c9b96037e72a",
        "constructed 720 479d69d371f817084bdab1329900b510b457143adbeb2676349b08c767b83a56",
        "constructed 780 58e31bfc96c705f41c8c82041373ab43c71f73bb8897be560513bb1d6b405f0b",
        "constructed 840 343d0c9c967d409670988984fc0af9d527daa942f94fc5a43274005390d360ab",
        "constructed 900 03f512164872ed4a66ec3cd856c68c8085606edae710f587a1b067868f95bfb9",
        "constructed 960 3b2150ec4141c57571512b7bd1e828f4b121a61a28df14eb8ac506ae3e9c892c",
        "constructed 1020 a19676eee5089994aee4031922afd477f4dfb5243c0ee4420350c1ebbff49553",
        "constructed 1080 e4a10b3b6f29c69b72618e5d4350257fea7a688425fd9cfcb3b6de24141092ec",
        "constructed 1140 33567bc91502d0cd2575b9cfe6a682524c2ab63d37b0fc4f536cec08676c58db",
        "constructed 1200 34620dfdf42105620c08a526aaee5265c623929d18f4e9f317b122ef2772d520",
        "constructed 1260 fd81ed08a1f96f41eda8aa6e7c5f7b7013e7351f4ba3d6ba4931273b4530f562",
        "constructed 1320 a43902a6ccf4b8d5267f063bc718825517f0d676d5fb1e975fc240c4eae79574",
        "constructed 1380 1cccc067d9afaecaaa1f207bd734b2cf5f46841109197edaa5068f9e9368585b",
        "constructed 1440 14581e0a04c02175d5df35c63c1dd43e8067619c7896f04cbc1fee7f34f8abee",
        "constructed 1500 431eb7cce4b69538a0f69c66a76a556c378a114e94f61bb6955b590603048bbe",
        "constructed 1560 e385691a667c3d72e969b121722f8f993fa3ca9c058aa3f29c145dd8386407ba",
        "constructed 1620 4409d8da59f7993c2c38497e179fb5d33594db590135cb39cbaf7a2c3709bc9e",
        "constructed 1680 12342019ca1579cd1bd24e9142d88e77b075dac43be7d21701b8a47994358a31",
        "constructed 1740 9b6a4a7f2cdf557d50c31c97b1b9c3a01812fd6884c4d1fb08c300845298ec08",
        "constructed 1800 60da74bb8acf4e6f5de4c3e07e1c879bffd8244ab72fd184285e6c93f68054b5",
        "constructed 1860 a577b0dde77fe025e3880ce4c62e232725b0ae78e1b99c022c6a29c2c641cda6",
        "constructed 1920 02d5307277f78fd0a1c44f4e81c4f04134e8522f8aaa5e85f695f9d613fb0125",
        "constructed 1980 5a2c30ffa1fb75f9df7bd0e3e61d1d9502987e453e3e3469dfdac5b9f68a0ed2",
        "constructed 2040 69178bdf3c7f73a70ffd3f034281abcba5fe3fce456d732ee20592a0b2aaec37",
        "constructed 2100 97cce1c1075a34b9cc20dd781e83de3d7015ee5ebc2817539d59da2daf918483",
        "constructed 2160 e8c25c28db31a38925a9fd7f22b4b653225de470e56b3ad2223cae404236fc34",
        "constructed 2220 dbf0042e69b3274b82acb261ef5bd17c8d6b249a9ea1f8066770876a1ed145fc",
        "constructed 2280 c067861b909bfe3cc8277224e6d8e75838d146f79c37f65520730d9c5dd42876",
        "constructed 2340 e25245b79601026ae79c1e2b2a587157fdc28ba30dc0c38c46b635f5b2f9929c",
        "constructed 2400 fd1677280a5d3cce0ac23fc62f83fe3893d426b3ea51f0b24e5a5018c44b1384",
        "constructed 2460 de279a2ebe1ad1c7d78344bb4efde48c0e9ac8ec124b8a0212cbf3cbb086a3f2",
        "constructed 2520 e9986bda6a1ca128c2227b403bac624ffaf108ef54e5fa25011874bac4c0a86c",
        "constructed 2580 cb25402f72a652de621048d15ab2e4ed9a48d71ff6ba90c291eba5423d40b2e6",
        "constructed 2640 db48415cf7e92d61416503b20fb9051827603ebd3013e317a9fa8e4cedf8197a",
        "constructed 2700 55682da62dbf23edaefc80bbc945a99f58f5a2a9155a88d8e471529ba8c58f2f",
        "constructed 2760 6207cee217b97bae15087963531928bc8d00a86cad86373cacc27938dca8c7e8",
        "constructed 2820 5710ec0d53b29ed80895212d34cf29c752d9b5174166bd5120719e4591f18ae2",
        "constructed 2880 0585fb2099e554288a99f50756befbe4db40663e8e6ad2534278a7a97a72d68a",
        "constructed 2940 292f0fea96de55b47f3e08da94445bc9fd82b516b6896eef283a80d44714eba2",
        "constructed 3000 1cf3f0dd193db1852598a0a4b1e1945ec64aa104170af1e8d0cd17965a9c3ae5",
        "constructed 3060 cfa20354b34345d96df3b7f967aefde839ce516ff3039029b194fa80038e32d5",
        "constructed 3120 dbcc087173f9eb7967fd2c99e5a0d73fd175881d2b30131f21bc6e85bb58d23a",
        "constructed 3180 0cccf45262ebe8e5128054247cbccd43da2f06c0327eec2aca461906222db2e3",
        "constructed 3240 4d769d8f64c49b2b20b356793a9aa89cfa9e5edb5ab85294234f96169a20a7a8",
        "constructed 3300 b1f29a94f391e6a8ea158e7684e9e8d1d9408633a868ed743bc460911a459fce",
        "constructed 3360 64bacbfd5bc2ec32ec09bf3e62184da072b2db842ee28f18f9983a010b389f0e",
        "constructed 3420 79df12c7524612f0516a36eaf1be190274aae1fc70ba6f71f9d2345b5283510d",
        "constructed 3480 df50f1c72eeb21fed98c06f901e30536c6945d6d66c129afc6eb0bf33b2418cf",
        "constructed 3540 212be53497e3dbe58ab067cd9a38301b9f68bf948bb6c0143f206358d9417e2f",
        "constructed 3600 d34c81e285e85fde5661e78e5b52edd0732ac15c0cadd2fb5f7859c633434106",
        "constructed 3631 ecc45541a13e1e1990c22d625563cd25b7f2d1fd1851e675f10f7f7649c5bbc5",
        "constructed 3660 aa853202d94ac536a1812e433b48525531826ba977b5ed92cd558035968aecb6",
        "site 13251 4ced37ba65ba64f8fac7e3a52f05fd038a42407222ddeab68e4387f7d91c0556",
        "site 13260 b6d3c63109cf33198f1c91da9a02fa701714a060d48343a8fe54fe3b3c2b92d5",
        "site 13287 e63bc02506e3a54dfd3eb04f27681603131c863fede6235dd8fe02e2d16ec26c",
        "site 13299 373c55f7606bdd9e59318a6b2ad38425cc6538b7de06ae7889d19ec819c7e5ca",
        "site 13312 c18beed4f2398e11b5f0e83d3d4e20c069ad335704a8b6f509d32fa95ac63f84",
        "site 13320 f024aa13ec37ab60d364d3036fe8221652e585ff35506c965ce145249eb5137e",
        "site 13331 7d9cab2dd97c45922f42ac93467e132f51a2d67295e980980e8fcceb9f749032",
        "site 13356 e9c8f5db5878f2b74377b3198480dcca1364ade8847300614529a0c4330d424c",
        "site 13380 024297b35467caf75defca250b4f933d1c7e7a4b5061757b5da4a7ed1e9340d1",
        "site 13401 980c81bdb2213c2bdc7e5d6f33ffda5de977b896989cbdeeb08908348dde752e",
        "site 13410 b45a135f9bf19ac68c24bca1a00a070c7482a4ec968eccb142b86ffd1f9bdc2f",
        "site 13415 36bd0ffdc76957cbe675f05a7201937b5359198befbcb39c2e2584243cb77f9e",
        "site 13440 6572d3a600c8efdaa7cd180b7a395256b0ea2ed9cf68c0bc76c362b35444f139",
        "site 13460 40ecffa7eca1a5db790d22ad72bce530ed0d7439ac9893d3de8db98c62d1697d",
        "site 13477 6471843f6f63bc85a902e7b71a9456ea4ccf432799ff33ab24fa0d677c36e37f",
        "site 13482 34931d47c4c53c46005d821b2168a56557018132b6f364d060ff42318a8ef996",
        "site 13495 826b2092da8078fc8c2a4df159e42c66f46105ad10e447df2631828c40351de4",
        "site 13500 6c4db6e385cbc27bb0b2dd2bca14ef53f45a7100319256f3d63b5a71e6eb86b5",
        "site 13504 60bfc2b52f665d5e6b0be29ede83c3aea10047c3f1be04201d9c58e2be6211c4",
        "site 13548 0d1de21c09d4fc0c0d9d1494bf68884df5ab0c924340f091212025e234777494",
        "site 13560 c0adf8377d266f34df3b63fce54daf18a070f67841f91720051bdaea493ff10c",
        "site 13582 3300b2175bc3bc1ee8e74ca54292579e833d0059f37ff8d3506bd94b03a7ad0b",
        "site 13583 3a3894ed58a1e9f2244f8828dba2a96d57b72c7071050ce4d6b3f7dbf1d750df",
        "site 13614 e1efc4eb8c19c28874bac7a8ca39e9a92a952034688571b353d08bc459f3ad10",
        "site 13620 7c3a60df7ab9eb7b1d3db534b7d615b32125e3f7990f71d36d1b1373b13cfbb5",
        "site 13649 be7133f1f946deba4da9264955f77a93bb971f7461494547c4e9be0ea8ffcf6b",
        "site 13665 e7451326d4ae2889a967e58d56cd125bbc798da128de726f5de1322178c49fe3",
        "site 13678 a724d24aff5239dbfd13dd26f732c645fdec9b6693142321cef696bd93eed3af",
        "site 13680 33159dbb72912b2b8f9138314a5cc6b37f56715ab4d4d0e66c1e082fca73fa06",
        "site 13699 ec5093602aa07bdee6f7bd70731649413a959cf10ef332962c9302f76100c459",
        "site 13723 a5d16b23b55402b009e424b119a43422a80ba0a938528f1701e5ac56c67dd2a8",
        "site 13740 8830b7d56bfc9f5921b9fe6c85864c1dec2dff8e3f4c90271ecbfe2f44b89688",
        "site 13744 f03bb0c9de213ae9b4c5c64660bdf8b7d5e9923ebb1d1cb2ef6c118b3eac0aee",
        "site 13756 ce31d9d33e82a36e54b9eb417ae3e486c220aab7fc5bcee945b7714d84f78f30",
        "site 13800 9d518d41c8a4b60957025cefb8b3c74bb7b090c359196cb521ee4faf0a47b1e0",
        "site 13804 4227c21918b148f59fa2ebff038501d466e945774d175ae62a40c4cb7fa0a650",
        "site 13807 3bf23bee9f240e3c1dfac73388b1e422d70d16f7464a658b8567e898734c2b6e",
        "site 13855 b397bca70493e05e6548f4b3c57b50719a5d6572d46dbadc1d499210e18185f6",
        "site 13857 71a682f6d92de68aaca1f0e4fcb9c4bd6fdb696f5996d0efd875e33f4d70cc6c",
        "site 13860 265adcd2e787f7e7d428d258e0f3ad3707695f76a5e0a6b2dac4e3b9c1a39104",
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
