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
public class CityConstructionGuardTests(ITestOutputHelper output)
{
    static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    // P7-29 seeded trace milestones (catalog fixed/variable completions,
    // the development site and its completion, rotation and horizon).
    static readonly string[] Milestones =
    [
        "constructed 480 9af8e57b599d774aa7a8b330128ff34f1cd5aea384cbb087dbd9dc1bd28a4c2e",
        "fixed-complete 2302 19a506c0a67ef54eb00e2532ecf0977f5fc1725c20b07f64221850aa3aad0dd5",
        "variable-complete 3631 5cbbc7df07e090fb03a90de7a7185e80fe61c37c4c955db32abf46bc063b7239",
        "rotation 8640 823e01c52f193748ae2eeda9a08e32cb72bef589940bfe2cd28883fe58134f80",
        "site 13200 0555c20c8805938fc199656fa7fc336a5df51ba178ee6b1b83c3221e65aaa3c5",
        "completed 13857 b7e994d39028bf72ac5f8ff5d048c408c34b2a75da4294289626b9d549362f03",
        "horizon 14640 440548eec86ecd1a188f6a81e428798ce703b46884d65dbad29cdfba8ea10008",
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
        "constructed 527 dac78c362dbb74b3ced211ea6b98542ddf26402cb40c3a0a616aecf6e24712e2",
        "constructed 540 cb2d5c93a0f80f7287bb17db6579f7f3024bc0ce3358ca5f794432f194f24438",
        "constructed 561 627eb4d1ab0f06356b09ec505f940f0cd20265395ef2ee0cf2bfab6a220a8598",
        "constructed 566 6677e28786d663cdcd5e6d973de295254ef823a33f59d842ff8a892fa6a6c844",
        "constructed 594 5c2add4f3575e460ffcf4cb152e6ac2fb9d005b12b1f8e104310013187607acd",
        "constructed 600 412b763eee171dc7ec5083a3858354fdf1ecaa8d174a94f6804ad4ee9551769f",
        "constructed 660 0a35144bdbbd885e60af561285bfb26a002746294c49f76a94dd1bdf5ff7f020",
        "constructed 720 ddfd0418d87ec395ad276d5382cfd5e46c5b15851999b4bb7c11f38d51360e00",
        "constructed 780 e96a97a3d7b59d3195aeb29e4f6bb9e97ab6ed46c406593a020dc20202cc0417",
        "constructed 840 a1f2adc270f68a22069aeaa1d45255a3d46ad419f4700c7d342c87607b30440f",
        "constructed 900 70ac297887050e33364f10912d52ce145bd7c49efa21aa6c5f4eb9e2f5f8f220",
        "constructed 960 a2aa6970f12f89be43e778d584ee01b655b3b1967252a806ea8806bbd878cfe1",
        "constructed 1020 67a3781f4c715331309698d2dd6c6b34fa430d15422b3ee8e68b7ca40d629026",
        "constructed 1080 ff1b970a50b266e301b0d7921a84a29363e090c85b3da98560b71e89f3a0fb43",
        "constructed 1140 74bba3ba4938217b0f0fbd09202828ffb8491a8734ef723e77c5895bdd3b3483",
        "constructed 1200 0a35fd30383b3dc73e32f77be84e6ce8e809121ff08be5d85c049f245fd97fcb",
        "constructed 1260 1fdb7733fcf106a4c93f0bcf6ebd1dd020e5bda69dac61f0a077fc3f3b89a7c1",
        "constructed 1320 f8d3f2ed04d141e0043416152e9a375f97f9477f985f2070cdfd033ed07adb47",
        "constructed 1380 5e9521f76d84e2281f2c8a9ca8e9fffe51ed52c7657cddea7dc0a0d6533a4b46",
        "constructed 1440 e49c4008116fe5bca33611029a4747ed7e248e15a23687620f95d105dd1595db",
        "constructed 1500 f60bd18acef11b1df62c6a2e5db388183a793f5893ddf9b6043671bbbd8f3cfc",
        "constructed 1560 33b98057902a8a3cdfdcaf14449e7526f80d790576557f5b302da45f3cc4893d",
        "constructed 1620 942262bd969efc81b681a974b949e61544545e26b1a99eb70912cca642ec6253",
        "constructed 1680 f230beed0d7222816a8397b9972bb02ebfb06fe1a431ea13ac3aa3f7b42afe0a",
        "constructed 1740 ea8c7b59d1e73e20ac335e67c582995dd0c8ebb8a54b35a34e36887301407c92",
        "constructed 1800 7d53dde5a92f571a1cad4ef8a6c518ce09b75cbf2cdc868bb2947c865d8fe648",
        "constructed 1860 b857f90620635d5360f47e76726689293bb96458fd2fd5e2a540f516138fc87c",
        "constructed 1920 7b9117f177f5b0d43ac90c0c01708902975251f28ab226adfb79eaa68b986ef9",
        "constructed 1980 4d667b0cfe83a9df7dd2d55ac195a2b8038de5cc4154ff48db3b38ac2b134afd",
        "constructed 2040 29f488bb1d5a9d3c5963112367ceffcf88d7b528af2d3bc04bc1785692760adf",
        "constructed 2100 d517de921780f21f6dde745c2258972726799974a6edcdaf01d3768ae4e91a59",
        "constructed 2160 5cd0e0638251db7d9b797efb3b8df919c7debc71d5df9465b2b4305737ccade4",
        "constructed 2220 8d5cf16be827f92042475c30ec94f465c4b5bd9be17a51d84716ad41986b83d9",
        "constructed 2280 d2031d89937fb4c787a10116d918ca67a3002cc2d60e2ad1f9795b436b9de746",
        "constructed 2340 57a95e986fe57977dc15afb37e16e23b0f7cb3c780ef0f831db1c973329ae4ce",
        "constructed 2400 837cd4df85b9c2bff75c18ff73308a9bfc13f9812598d7392d3c7ceb0303bf5f",
        "constructed 2460 07a74de93d2175870e265d4d5a8bf23b08cc780b5b1ca07af37b3f238279d0b7",
        "constructed 2520 6d729645a570dca1d86644ad67ad96a00173adf11e2982a6c40502333b166f4f",
        "constructed 2580 81bbe79a503790b2638263ae0e2711e2e86eedf85095eac22976053df92f69cd",
        "constructed 2640 251ba21cd940b0c4cacf55f31b08a05aaf4e89df2df72d84c0113777f66127ae",
        "constructed 2700 a4d9503c8072c0db1e3d06e7086f780e921e96ab69bdfc38e4ac2f38c5df6d88",
        "constructed 2760 3f1d4e0f3afd4990796625b3feb6c08770c7f59b1b0d2545f797e78e29f1c95f",
        "constructed 2820 789ec73bf72c34f14dd4678a8f5b3d418a10ff047a6be68c6ac21cc82dbc0a5d",
        "constructed 2880 f6b0bc76bfa5b11856c6036a93568a7a987969fdeddbd971acef18c0dabee82b",
        "constructed 2940 00577f0162dbf27d9aad85612839130d7cebe900f6a6e9bfaaca167e610a7319",
        "constructed 3000 ba214c2bf088dcc7ae48eb5320cc4a259689406bf994f22379b8f9909bcbacc6",
        "constructed 3060 e2130880d19bc44629b01e0e358dfef1a25b4d3ee33c64d12175a77ca8138f11",
        "constructed 3120 96007f2bb39dac81626c30ac3f12aeead0d36c1217b0f2f5fc8203296c518ae0",
        "constructed 3180 c13b3a4939b8ec3a84fcee10bf494849f9ca5b05b622ee1c2596cb668b35da3d",
        "constructed 3240 dd4330bed54544c0ca6ed706697a8e63750c432b5332dc6856684f9a921fb864",
        "constructed 3300 8d9ea97a5fdbea45eceb23895f853af462ccd3eab67544068f9723fd0770d63a",
        "constructed 3360 907f24470c6f93ba085c76a8b8a0b6737476b72ad7985e5a9dc7af7cf3ab5ecd",
        "constructed 3420 77af38fdd9424f033bd8ae8afc92d1978198cf779c1bc2565a37fa20c919b8c2",
        "constructed 3480 74eb55156a20975d4ba394f27971b84da70d6870e94315592094a7726851c70a",
        "constructed 3540 20ab01ee21d3c3a02457bd2075e0321ed7ea25777e14bc9937c374bb77312eae",
        "constructed 3600 132e141623705a1d34a0557c12cb5f83abd63926b6f7060a12896bbcaf58a7b2",
        "constructed 3631 5cbbc7df07e090fb03a90de7a7185e80fe61c37c4c955db32abf46bc063b7239",
        "constructed 3660 d3dc21260cde68aec07f6a0ae24c84dfd1a5233b0213b7e3ec63572ba32c8c58",
        "site 13251 f856164722f3952db4086e08011751fd48881f42e8167995b0e2b712bd2bd14f",
        "site 13260 0d3e965dd308bbaa4848b96f5513051abcc66d2d8c1459acf3d4beacd1704b3d",
        "site 13287 a9b655cd8e5c80f94290271f6c55283fd752d8837c8697af6f7a97ee9845bde8",
        "site 13299 b780b2ed0cff6da737f3fa83578599780781bd9224590be47511e233a6a0f5e9",
        "site 13312 b31057eb914cd0ff3c163124ca342568b61f76c1379317a5e43fc39f1c66b498",
        "site 13320 237ce5c5c9876551030317ac990b286ac89b5b9a6a35e77d9732d477d0c3841e",
        "site 13331 7f16f0528ad829f9028674a2760c969e1fab29d2df14a0259aeef4531478cc64",
        "site 13356 b726edc00bdc7e7ffd0df93a0bf48b1e7ea77ff71cd28e712617aad4182bfa3d",
        "site 13380 58abdd35b40bafd3878aa99a8ca3faa4ea680c9b89b3102697c2f42eb7e74675",
        "site 13401 f0bbfe2a3e581f716e1e236f6c82715bb2e4c498ef285fd982faaef4cdbd00e0",
        "site 13410 ab234f2523a599dd1e6c4b5e642cc7a649aa6a875bc81ca43536415b493c8d90",
        "site 13415 3401a6237723abb9ff3c0c9d51412711af668a83a16e3df8251b3ffac4c86871",
        "site 13440 92a17ce312b75e3ac351330f84cc8b0dd5c014c068aee91018d4b61821b66e6a",
        "site 13460 22892fdd60d78b410bded3e3fd2e23bd012687079454a84f084fcb2e0dac5354",
        "site 13477 4c62fbbd9f72a12c8f8d93dd6e9b5e33a6600a004493605d258138b75e16cb53",
        "site 13482 b435583147c62a0a16a33a49964d3631558980747d6abdf1fe612581c0b83883",
        "site 13495 f54e6faea686470700903fd747d5acbfac43e8db9544e224f6738dbcca062864",
        "site 13500 a46d60ef67c7ac56af3aea99cad67362fcb57232551217e632e6d1e1f5dfa24f",
        "site 13504 41c7fe6e6e487b0c8b73fe4a34592340032e0dc912e0b093232bb110447f8e1e",
        "site 13548 e1ebb5c577ddeab0af401b7549966a2400caddf81a96a45fec1902d57a6d449e",
        "site 13560 0f75eb57cc04b210e3fa07074263c9032f8c7415765876db0d155f754eef8abc",
        "site 13582 88e0d02ad806d0a9b2244cf9f06eff240fac59c927e29ce969b90db62a29c863",
        "site 13583 295a9113e201dffb33eea5db46762d341cc1edc2c9a76da8b177d7ffc0b6334e",
        "site 13614 07947ef61a12427ef67c84bfc0c53cedf338dbf2321c64e4dcc31fc5727fb644",
        "site 13620 04fc213d7a28e2916af06662ed1039793d50e8a5e3ed2c2dc03e794410d6731a",
        "site 13649 1be389256d941684d2bd36b0ccb1f83ff2a6565aacb0fefc560ec81c3dd17c50",
        "site 13665 087a2a88a8286620d9ebbd3907bd3cbd338f1cf5a62e668b69e2fb21638f2b1d",
        "site 13678 aab9c5780484a48ac7aaabb47bb869c69c061fce2a07ebd0c75092999e549eac",
        "site 13680 b0936d9f8569d3ed62cbc8f1421ad1b1a203e87d1ae9ee397a297c7651919aca",
        "site 13699 b5bc25e775a1606bc9287fd121928d8b88252554c61a9c2b7100a83365708a33",
        "site 13723 568451f7f33cdee3d89f371669afe49ec5f2b5ae6be0e18b751aaa8159a3ed12",
        "site 13740 33a15d9a6646892fafa43b9bbfff8bba157732891c0c6433607ce325527715af",
        "site 13744 753f9c77e570d60512e4b1c975a1e2f24a0827959aa78518c0576bc21b67a69b",
        "site 13756 3498e70220ed1be7ebdc94fab93ef14c046e5d9ade483357104808b8fa9f4ccb",
        "site 13800 9070582012ccb7c50725072475ebc76c9c4d5fe789d21d50824bea4b7ebe3357",
        "site 13804 2c243ff7beba58740be9bb2689a439b4580559f93e6f9f4cf5b801dff2872f24",
        "site 13807 b619f2ca9d1814861384f289666edd8b2cc188afcfdf96a49facca4402d679d4",
        "site 13855 dfcc1b507237009f3bf7bac5d88e2a7a1aef1522c547f8c281c705c0d3f79e57",
        "site 13857 b7e994d39028bf72ac5f8ff5d048c408c34b2a75da4294289626b9d549362f03",
        "site 13860 c1b00f2d18e5c511c4cafc1a63edb8edbe0bf961b220f2737796bf947fba9a06",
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
