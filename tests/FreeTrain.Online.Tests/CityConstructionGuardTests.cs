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
        "constructed 480 06c93452f3032525ffdec340ae6d7bc52addc3c8a0969c6c422f529a9e6a2eb8",
        "fixed-complete 2302 0a5feb8aa7309f402acdc9395fae75c063894a7b96b9310a26cb394089e26fe4",
        "variable-complete 3631 7709f73fdd074fe80194b1df8c7b3156bf8b5b77cd3e2a318217b89ae92c3774",
        "rotation 8640 7d4e00d8fe207600d95f454f98af6c84f058a8eda1c74de3f6509a16d50bb76d",
        "site 13200 bd6a86aa19530f59ddcf4f40f1116742abf2fb00889ad0c113b7f56a8439b395",
        "completed 13857 34d45e656e0cabd0b8deb3e599db2bf10be762e889e6d8d6b54c377fe70f7208",
        "horizon 14640 812ee97003f729f4c45c08dcf5e5057f4a13728c1b7a47a4d3871541b05bdace",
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
        "constructed 527 67742633905e00617bb8e4d61178a7940db43619404fb419f88f3f03e88e08f5",
        "constructed 540 2c76269a56346f08a4e932bb8a0ad95088743c5342ba914a15b2746c04979682",
        "constructed 561 296cd7aa6a7d35b465bb65f70de9f8265a9fd759e2e5372535ec9d03f3dd5f7e",
        "constructed 566 03cd4261331fa9119630cfb831f5f1da6b0b3e0741eeb061489c351b965ce625",
        "constructed 594 16f5bf43058d26c2a5c8a7f8a6c5681ce7aa484b22a93e12e599d23814df2cf2",
        "constructed 600 a74baa09f9840ff63e3149ed00c1ea07b07f167487597ad703e978f6cd5937a8",
        "constructed 660 0a187a38acba563a24078b0fe859eda4d36fab4cd8b85a4dd415c87d647de087",
        "constructed 720 5dae0152b6302b9b30f7d7c10cc6922604565384b5ffe9f743728abe54a0300e",
        "constructed 780 772041485b26107cefb0b70bad1720dca3b5046725847bd45bceee2435d7cb1d",
        "constructed 840 1b68d0201c102c45ccdf04e62d5bb140523da6f17fc5f20029e169039a5a3521",
        "constructed 900 3e940caede3fb18b314dfde185bcae1dc59209d3b2d1251cc5e3239e4ca9be8e",
        "constructed 960 daa3e9d5c96be1f25e8e53702e9b569a86dca6b41d43b2198622fec2e192fdf6",
        "constructed 1020 20a342364023ee790305b741eed430d771a241d5024d08ee9c15b52dfbb5492e",
        "constructed 1080 c5cf16a18db31f129bf638e4b8fad39e6f4b697d3a1129668a4c3df0affee51b",
        "constructed 1140 6f76b118b6f5665aa671000eaae82a782441ba64302ee10bb50788d37a3d3f76",
        "constructed 1200 0b1f5f89094bba35ee58622775b36911733ad7973c19c59e058add02d41439d7",
        "constructed 1260 b7c0f702ea95dcd440e5893a7877c3bf4b134c501b8323ef9883c9aa9e5df80f",
        "constructed 1320 829c9423bbbe49059968be7e2a8dfda222fc9a62117aeb0c558e0973564a3602",
        "constructed 1380 f464ba2c7f21b9fdb98f2176bb5e84093d9560392fda48e3be42b030c3cbd956",
        "constructed 1440 ccc8da37597420bdf77d6a7a14105565e2e89786268fa91676228185a357ab44",
        "constructed 1500 e675909e4306b3a93f7cf8ad415b26dbbd39295b6dd4882baf481c6feffca143",
        "constructed 1560 4c6c1d0603697d4eb788f3f2b00201c5a4f0ec4a7bcb33c30d16dd4c2a7ea4c6",
        "constructed 1620 dc362b87c0610b997ead044a4a1ec457e0f09513002de5f5c337682b4854a7e3",
        "constructed 1680 16dfc5e99298967d78bb4e81d92071e29c86249d16c34ada8fa577a854016a34",
        "constructed 1740 404ef9284e43b371f71c8aeb0f2cd9fdc5c796ea207a999916e4f2bdbd81eb8e",
        "constructed 1800 a749f49d9f98345ea7f9bffebdd150c30bf7a87e36d2fcafc4f08a107e4e666d",
        "constructed 1860 c9efb002303b318c68e5a5f0b8a2c40c8651389a72f9692798dd97b445288c2a",
        "constructed 1920 a9d4083d1eb0b1833010838971f30968b4c54266d342f5c26eb33e4b271a7171",
        "constructed 1980 6bb4a6de439ba727ec773f59944ea7081a163e0123c47b41d9f47d4d1961ab78",
        "constructed 2040 1b919485bef6de889f5d4196aab3908327f248b8c54bbf02d66b2ec95d7e3a8f",
        "constructed 2100 412d4431509316ba543dc35e69adcb06b0f3df86c9ab2b0739f468aa7d7c6f77",
        "constructed 2160 97db1bdc8cc2eb6a6a2c48d77e7bc7eda88cf631133ec9b6728819e61ac75eae",
        "constructed 2220 3d0a5b1d6b900a793316584058a5ab4076e2f79e1ddc5b936e8e67d8dd1c6605",
        "constructed 2280 48196c1f941dab46d559960b41feffa831f6034bc2bdf8a783d4c3c09c6156c9",
        "constructed 2340 f16bd06adbffde2567281d13729ea1c93c4ded53e63f62e8dfd67655c2a7c42f",
        "constructed 2400 88d9fe2f037f59a993fc2f5853fcd779de175370cb88b5fbb4506c1f72d76ca0",
        "constructed 2460 5f4409db43a86a8bc2999c6f0fb1611665bfdd73d6bca77b2a3ea950b3093c9c",
        "constructed 2520 8b700e91d798599b9273ca7703963e63af07635374fe1814c83b82107dba0567",
        "constructed 2580 8f61dd39d0ace02c021c1a2c475e2430b2c6ff8cc1f1531c6fd5a0b4c0bf447c",
        "constructed 2640 7a9a5547d2936d885e650dd38399061466dc89c7ba93a6943f421c00ebd93ed7",
        "constructed 2700 3df5057325adde58715963281f581de6154227dadbe47e372a0189eca6eb4c31",
        "constructed 2760 f2e76a80ec9576d6d6ba2cbc68125b5da959d37f87beb4984c34a1b2f3e5adce",
        "constructed 2820 293b63967e9ce78ef388ac716aa26c46a0af216284652f673c3377d69d73427a",
        "constructed 2880 5e88cc07e35f5310f7a38a4b55fd8c3f3ec6e51f4bbe01110bf35e2f38dc57cb",
        "constructed 2940 cde3913e39c101e117b9320cf0461da3034aa726a981c0f3f8ad3d590e15f8e8",
        "constructed 3000 702d6b85df1f786f3daca4bd150783bee12bd0f124bb1883c7093cdcc609e4e5",
        "constructed 3060 c709873f4efda0575fff38973ed7cacd2707333eb63098757c4c36f09420468e",
        "constructed 3120 12dfe0f025984a1e8aeb6f47b3defd8d2c31643d32023259f80d59b05e6193f2",
        "constructed 3180 1eb283111edbb38f74d721aab027a1f0274e6d3634cce5cb013419c99a9c18dc",
        "constructed 3240 2df1a6a1190725427d2b0d6ff6866f1c1b2a8d0dc008e33c2e584f1c4433a2c6",
        "constructed 3300 a8a8d68f4f9a294c23ac8d701a8348053d0e79a3973329114063654a41b92c8b",
        "constructed 3360 429800c2b44a016e4b452d11990c2d9bd05929e852f6cb80766c0d294a89e74c",
        "constructed 3420 91faa8b8c6def86476dd59ed17d5105cff43a557fdd3cfa50fd67aefe8259ba5",
        "constructed 3480 edd8d3081879090918fa5e27e9b2c5451b24fc8d5da192025fa7a17af57db5e8",
        "constructed 3540 6f287fe91dad36d6be0baa976a88610f41bc8797762736b2367806a20d2a0f5f",
        "constructed 3600 9dc061b2b4ac9172485a56ff9ab749c12d56a5692497919ded0308d9445e4a6d",
        "constructed 3631 7709f73fdd074fe80194b1df8c7b3156bf8b5b77cd3e2a318217b89ae92c3774",
        "constructed 3660 1f740d8ac006c3f76ba3ac8c0dc8835deebb802ff48b34656285a0aed7307907",
        "site 13251 ee4f4d2a82d08a334fc8046d3891b9ba10de81f43e3ee27cc661446177caaab3",
        "site 13260 63a5fe672c2efd1ac93c614fe68ef1cf484e7c2758bfb095411d51b0a61b3b51",
        "site 13287 03a973d79bc6cd31b37bb2d27a5751c7a121f3756e0f72e07bd75788f96eaf66",
        "site 13299 28d3b124b6408f71981bf7a6a5280c7f70946f7b71110b7cbdd6bf29ab736228",
        "site 13312 1ac93b2714bd8319cb374f818bcf64a4e242369e9107e2a93e5102953e8cdd89",
        "site 13320 155982af70b10867cd470f73249a1da4a5d76c9302c4bd6c885f7c84815e7853",
        "site 13331 84358ab44b43093fc47ff370d93a67baab15a62146c7a5e168ffba4ab1f6d4f3",
        "site 13356 32b41954bd2344a9637846c72f6d81e2b184933497a627af9aa67ec6afb81be6",
        "site 13380 bcc832f85fecaba5a3ee29843f17e0ffe3a36592f8c83c477502e9588917be95",
        "site 13401 1a206a5ec33d051b6927c5fa4cf32f7be7a77e00ee93ea0490638402924870ab",
        "site 13410 c22ddacd91fa9a80010c8d37e6e9f50f8d06a92291447fbbc6f1d853a992d077",
        "site 13415 2197161a5978360c096fbfee38451767242bcd99325824169eb1b73e24f12776",
        "site 13440 2319b48be795d2f239e351d9f917ffad15094761e848df7b592618756dcc6a41",
        "site 13460 105d5cb7b2a8a40f6efd70b8790fd94a7d568559b04c50b5294bae0bf502811a",
        "site 13477 f1a1ee67ce7690e14b04eea8f95ca2469f38813cfe8284abc6607c9593727cd9",
        "site 13482 5c2b239aac91bc4aee09da3cdc6c5234d55e4652bde5f95ded8b967429908ee6",
        "site 13495 e51c6467e2baf0caa5f6d1405471f7f36b5a2db1b8cda91487be3edcd861dc2e",
        "site 13500 59361bef21252ab71681e67d74a4004ff5228d150bab630b62f731b9a7552ffb",
        "site 13504 5d6ee29e6423b1f408446a8755b56746dd9b32270fcc3b3d4e593f64e41fb26e",
        "site 13548 6bd7619575ef701e33558dd1209d815eaf54e02252f426fcbe58c7323ae4c358",
        "site 13560 8d8132077c26473ef1ebe257070fdee132136968e50572d0d7759ccd1ec204e0",
        "site 13582 d4f874df6d807754d734af96001748e0d4d974ebaf4e5071df31b99b096619ff",
        "site 13583 082d3a0cec3f0b2a55a61de37273b3a31c50ca53e141b262f506956416b53f05",
        "site 13614 9a3f144b67e56e770c25aa52d1fb1217d1063c6da3ddccc3b3bb1c1c290c2953",
        "site 13620 720bcb18f1e253694ffb07128845e82420b30515c27f301782e67165a5081d10",
        "site 13649 25baafb79dc4fd2dca3ebb3c48b54c17522bb5101cec3308bf705df7c3088a90",
        "site 13665 4cfdcd84c8ee9d923f7aadb1dd5d04dff8aca5b0db78935626e0c9d9135c0203",
        "site 13678 280eec8df0c5ed19cdb5ed97c3970c961456763d45322f9038b1060fbb272888",
        "site 13680 652d79e99e4efc833cc88d3718449003995f6677842da3caa15d5d7a10f67123",
        "site 13699 ed7b5045dc076b1b2c0052d3f11b9dc3c99d8bc155f3aa804c9fa8ac222788f7",
        "site 13723 b0c39e48f40697fd648c030d9df8ec067806fa31c16c60e7123ec128ec19f435",
        "site 13740 fed85410ecaf8bac972962a623145ececbcc52043b7e8f1e5ec6e483922e2390",
        "site 13744 9c4f44c563cedb53a476412705f8564b707ac4170e97229dad2c3b2f09f7f54c",
        "site 13756 9bfa6412244ebe0d61b6211528e4abe6c3edbbdf9b7247895f7a329fc6c2248d",
        "site 13800 6ea2607b314351b68c16ceae9baf0b9091a5c9732c9ea1b61ad0511ba1864b6a",
        "site 13804 69d418111558f462addf3087407d342b1ab37fd8970a624f120939acc94b94cf",
        "site 13807 16ff4b38426f1eefb7a5ee70e535f8e6cd4fcc8ef22a63b0e0c4508e78840cb9",
        "site 13855 ce0ce3e6906ec57ba4e4682da7903fb05ea4b4735d17ffce532b6caff154b26a",
        "site 13857 34d45e656e0cabd0b8deb3e599db2bf10be762e889e6d8d6b54c377fe70f7208",
        "site 13860 eb6f1f7c5b5d7a534d50b94b9a3ab3f31d0076e3ced6157876fa2470b02b33b3",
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
