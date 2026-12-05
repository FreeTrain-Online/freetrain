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
        "constructed 480 0d407920c8990225803ddf153a57e0761b52ab431b4eb31fb91900c29c786e5b",
        "fixed-complete 2302 ece81fd2223bf983e81b26050a2bce074046033b9b44f064410b6e08beb7bae7",
        "variable-complete 3631 9bf4e779b7eebbeae994163580774856dbd589d7327c76561d7ffce228aad6cd",
        "rotation 8640 2e14e82aa2631b02fdb11d4f451d741ae303230db7406ab70173754de5134b01",
        "site 13200 e794d59f463920caa64910c1fadeef92b913b10b5b27e0d3bdb0bb2ab1dcabdb",
        "completed 13857 335bac35dc93b7938e7fe2ee44fadbbfe1ce8f046c54446f6291b368b554086f",
        "horizon 14640 b07196a206bf07f05a9e409714df63a73ab7f0876b576fbacfc6cfcd010730e8",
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
        "constructed 527 4d375b804fe5a042063db637f43b7f5482bd16cc5a35c09a1c82eb7b4ee5f8d0",
        "constructed 540 90fae3038014d59309fcf263d092c31f744aba284f7dda15c95fcb12e8577e12",
        "constructed 561 60b3c243ebb6665adaeed6b2e9e1e0c62aa2e0df8990c3cc5fbbe79e7ddbe6b3",
        "constructed 566 bbf721f246b729bccaa9fc40d3bea1b54348aaad1313adf5940e6479d3a300c7",
        "constructed 594 244cd768d8f588e9dc0e050a127894b00af6134c7ba18c02732342ac625f473b",
        "constructed 600 e2d870cd42c8be7f379d6e78a6e19f276ff24cd762e196d317d723ec1e13897b",
        "constructed 660 59a826498dc1713241c13564457737bb81a949e1009f093ded8d8f51e2b9e1c0",
        "constructed 720 5bec2a743aa9c925847a99436f21b803a2445868333e1126cd8705597d7aa28b",
        "constructed 780 4826a6eca293cbc284e41288246b8e9724cf6e1b4e2ccd0b0d1b633b07818c1f",
        "constructed 840 adde3455430f32e7d9c201b0b8c8ec9497519637128048122726ed31da681aed",
        "constructed 900 1829a303e423fb96c2a81b549723c291d41477190cc138f89981c68db716a800",
        "constructed 960 2c9420529c35679e120dd0ab9360762803578fd21c651e55b731ff8445208f98",
        "constructed 1020 12bf5823554f6fc118d1136a08cbc882930b60610a73cd1abf0d201bfeba41c1",
        "constructed 1080 1efe174892cb8d0d2020dd3d9358ca41963fbd9ad85d3eb10f9548c9f1ccb2d2",
        "constructed 1140 0240ef0bbdced3aa3f464ccf7a42da805120b15c6d7038f4420e3f1c73552190",
        "constructed 1200 9896bf257477d37d8d53d77c6a7fdf25b2f9f281bc0c0761ef30a0cd1c2a1b40",
        "constructed 1260 21a77c92580a9eccdebb527ea52061cc78d05ec156cd7572ce6cfe782d2bc8c1",
        "constructed 1320 6ff99a1a95c1cbd02d2f8f8dc59cf1c9decb9fec2ee4400342434b3423b06ab8",
        "constructed 1380 4c54515dae0e79a3c0211bcb7f4da06f170d360dc61601412482710751378917",
        "constructed 1440 7a0065141454de7cab6aa576489e6651fdde0d66523a0b61b935e543f4602154",
        "constructed 1500 ece2aa2853af508559e138aa7498b2683320cec861005b76f7f62209c256e16f",
        "constructed 1560 a39a3c6d76f0776d8baeb576dbfe14de7b2adc50d4c2a1fe049d51f6520e2813",
        "constructed 1620 5a6e9de83ec0688a8a9fba84cbee13b168c331e042943cd0c41dd911938c1eaf",
        "constructed 1680 ef884060ac41f29a971639cfd50874623fe0d737aa56c0a9219caef766919495",
        "constructed 1740 d399c4579cdc821db9fec7baa6aabc45c5e3ee780329435cf2c18f939e5f5bbe",
        "constructed 1800 4dad42e2304c654bf4b97b21c10acb9e94cfdf1f2b49c0c45594710c3a36a6fb",
        "constructed 1860 aadb1fe436f767dfeee31dd568de05f80c915dd4e3266f0d6303f1e768625748",
        "constructed 1920 3b03cf02badd7fb915e08bbcf371da3cead2309692d36f49e4a0a7be4907d2a3",
        "constructed 1980 c906b461d99cec5fb19f81f2fe1222abec2281d6c102c5ded4b54745aca0e3a1",
        "constructed 2040 e092113a09155690590d4d5c9234fef8ac2ba9a6add48628e219f3109950c632",
        "constructed 2100 128d3d4bdbd65ab9a6fafbfe30b1539526c8b9d3272d92543c71a83d4e1ef55d",
        "constructed 2160 da92b65a0618cdd7a1ed7814d0185a8ac146b635d4b64fb54407ec6db10a0ed2",
        "constructed 2220 6fb216460be601b6d4800fe5f6354c056cf0d776f43103b008b574a7421d6038",
        "constructed 2280 e98cd47d32e4f126bc9cb34b7c45e4eeddfd67424e449ecf51b9fe2ab09c5e08",
        "constructed 2340 2f562f89c8ecad800cbe90fb2f400e7727606f53ed27c01717a4c158d8bc26b4",
        "constructed 2400 a8eeec119b6ae6dc07b2f92f9139a3da80dcd26d75365fa1351c42267b8a9060",
        "constructed 2460 9ab193c9acb64291e3621e8101f531a68389feeaa697ff442576b97e95693a48",
        "constructed 2520 2df9f09e5b0a705ab9955efe6c64cfdcf838ebe33300ef10487beb3c721f32e1",
        "constructed 2580 c1102a3944a7b6b851a001d9594fe1a8af21226212a46eb8247ebb7443665da9",
        "constructed 2640 63584e0d451b742d8146663d5e4ac8aae4a26c8ac2ff8b43cad73fe658d7ea2d",
        "constructed 2700 f453a580ed1efdedce6dd1fe336c08572fcd8c9e28a06523a24e2b3cd40c0034",
        "constructed 2760 a776dc6014ae0e0bf1594f974c177fe160feb6ead9b0673732cfcdbb55891ac4",
        "constructed 2820 25cd75272d4cf8b884fd8161c0d448d759c9bdf570c3885b1d42bba124e8db4d",
        "constructed 2880 fc164a5083d0e44b793203ccb36c8a51922283087a8d1d29b525f1249b627beb",
        "constructed 2940 af42aef84a0fd0ac2b442a4c849103ee3ea93fa2997568657bf1e0ae34cc4b3b",
        "constructed 3000 912ae52463716ec7f2e3c9cfaa3c0105b9e672e92242ac058eb2b9c213baca6d",
        "constructed 3060 4835d9ca835ea81d86591a77a0a2c3a88f8f6561f34e7937d366baf12a35d039",
        "constructed 3120 86f87e1580cf56500cd7c3128702027473f9dd0e000da35307c5e565dfe0adaa",
        "constructed 3180 1c95bdad4ecb5b703b29499a7b54b4edb706f41994aacdb23869907aafa6b176",
        "constructed 3240 dd12323d9ce9ed4b3cdcdf99df76998d11bddfd06dc74d0df08d65aa61ea4be5",
        "constructed 3300 774d5cf9b08eed75d0c9cf223e2055d29938d3a25d7064137ea325ed42a04771",
        "constructed 3360 5b487514e0e61f90cb7eeae22df447a5fef36079eae1e0a1ebcb8c38349b0efb",
        "constructed 3420 5a22433c1afc25e84d985984890b2c60f977222f8c07b2364c924c3caf0c229a",
        "constructed 3480 48675643dfe9b4df4ab2930aadaf107d98ce17faceb58ba31981a90f15b41379",
        "constructed 3540 8a69d13bf346e4b61911504601bd297836154e3844aa8dec787022a985136852",
        "constructed 3600 a423970960666554487b162b2b69cebef3479247cabad45ca157fc3bd9b36bbe",
        "constructed 3631 9bf4e779b7eebbeae994163580774856dbd589d7327c76561d7ffce228aad6cd",
        "constructed 3660 87b57117c5085904a1726d4ebbe37f3881e4ecd4e089044860fd6efe13483d71",
        "site 13251 c891996cd7c276b7fee81f328a0cbfd3fd7c0c8b4d402e1e890dcbe2019bfec6",
        "site 13260 4df5dc2c5e35e3d911a6909d0cd210544224a4319680d7c502ee578fca7b085e",
        "site 13287 ac3200f30c67c938923c436125ed03aec30ed7cb133e8a131b15ae2126be84a2",
        "site 13299 4bffe99016c82255d57ffe673dc49acdc58f323de6f16089331a698fcb2424f3",
        "site 13312 998cc4ac7fd49cc0660e6afab72dee8f0e94bc8bf8cf6a22f1c05796f99f2bb4",
        "site 13320 367bc7a4c0b73ddba650752432fc44b5f58b6a734907c8e9941a23818185501e",
        "site 13331 f97ac77debdc9671b9bd24634273212c825330c49368711e699d7f91f26dd63b",
        "site 13356 4ced2ed2085abee87f040651eeb315b7ef143c4f02223794793d207160f38997",
        "site 13380 560c723b80c7313f6068d4270e64dcc2dff5dc5a11ce60a6ac2d2c0bad8628cb",
        "site 13401 7523d91040c95bf7647fde78d31505179d40c176e3cbc891fdd3d81cf5181c2e",
        "site 13410 c2c5bc36b1b49594661cb00783b406fbdf797073a11f2a82d4275dfc56372e51",
        "site 13415 cff8e4ca2d2d9a2eb0c7a1009c45255b2e2a2dedffc67d13bd8963c787d4ba60",
        "site 13440 8a5567c1142913febe8548c2149fa8358e75f347c9191fdb4b30854291d95172",
        "site 13460 a5c9bb9fbd30eda22a5986d3c9eb7b48c6cc81f37bead6b835c0838cad0c4f62",
        "site 13477 114d8780164952c5827c57a7b41d8b5e905c122b93fa8af2cea12cd528a0879e",
        "site 13482 39c90f5394821df71715b0e65c9bf2a3458c2dd36e711dc1115956b00e9e3ff4",
        "site 13495 f86bf615cdee1baaedf5d34a26bf5a85ed7f5ccf2484aeae909fe6ecb5b2ce17",
        "site 13500 d14e52ef3e66b8edb50f66580799def51d7581e1d7f5214ceb0ae38634b00267",
        "site 13504 4bc955e9d77941922c2d58b34edc607fe8a31402c2569c6c628cdd4d72b7d27b",
        "site 13548 3c8c180563f2ad25e0d3b41c05f287209800c59696faa0d0f6ecac4a4694b0ff",
        "site 13560 264d0ed6baa1eb5a7eb88289259cfa72e153104302327232ba6323182d279eb0",
        "site 13582 2cce2e131b95dab7102cceff8b5d4623dc57c01415183e321ea3bd681fa2d3b1",
        "site 13583 727f9a1c1d2dea2a133aff9382b6deca98a5f3498f28ce0e9d4794217fd001fd",
        "site 13614 7b2c24e33fad0055e3df842492c0b10e17a490b40535c2a34d31653450015300",
        "site 13620 14f47ad00f8d3d842f09d89e7c20bb9411078548adbbd9d9d9b67fc004317b00",
        "site 13649 5468dca48acf07ae26bf9c583cf59dd51d286695c026bb2ab331150e0e07fac3",
        "site 13665 711fa574220fede1ff94906cf7e951ff82716ff1f8744aa4013f6ea29921c0fa",
        "site 13678 e1ba028284a85c6a1d80b66f67dab3dad050e122331dfdc727d5f2a77119b8fe",
        "site 13680 977872bc7b89e2c0a8532bcd99d6e44b1798f59d0e8c1aff75e09a27753b0aad",
        "site 13699 78dd4c7f5afb3df86589a9c5eba33f1dac0d8768cc57d58c56c06d536be57da1",
        "site 13723 c740b6f364c4c3dce1d028fd88e4def09714e42966d7ba76c4aab4fcda1d5978",
        "site 13740 7eeb3ddc308a7f386e9dcbf798e6eab3d39e94366c02a1d309849d4731645fa4",
        "site 13744 44e78b3bd14d95c64cbb864da05c265964f6b2bfabba992cbb6a4c10b43239ff",
        "site 13756 1e2d233343818998f8f1895f8b6ea7e6ec9e9c04ca32d6a22dea14db54a692c9",
        "site 13800 866b64c7e22cd98c89e86b3cecb6223c920f0c0d2c1ead9b90d46d83208a2d8b",
        "site 13804 70d303b897b38c8326e6bdc9b60623367c44cad56fc269538adb1c7ab088f7ca",
        "site 13807 70f45d99a972fe9e86dc906ba7b3b70bb2b382cfe6519b8c35a11699cdf5b498",
        "site 13855 4ee055d7df287691d1c6f61ed9dad16a97de4371d1a534576f1a063aad685846",
        "site 13857 335bac35dc93b7938e7fe2ee44fadbbfe1ce8f046c54446f6291b368b554086f",
        "site 13860 7cb35f42039c037182b27053dee06d1a98d7397b3d07afbbb7c2128cbe77f30c",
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
