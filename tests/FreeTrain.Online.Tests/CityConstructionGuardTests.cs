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
public class CityConstructionGuardTests(ITestOutputHelper output)
{
    static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    // P7-29 seeded trace milestones (catalog fixed/variable completions,
    // the development site and its completion, rotation and horizon).
    static readonly string[] Milestones =
    [
        "constructed 480 10fcfd207f8af93672906700b72d3ab342716c04c8af32f1fdd338965c53e858",
        "fixed-complete 2302 3e3230e8bdc738b119a10614082f7d08d89c448113cc24cbad788ecd768c4c91",
        "variable-complete 3631 607a8ae53676f1712670812d33a4cbadd242f0b6c4f0279c6a0ed05468f7d0b2",
        "rotation 8640 3e45b159cfecc72acca842a9dcfdc6300f0d9b4fddc871339ee8a13748d0178a",
        "site 13200 089a6723f384598199c845aa611f531f5b41093afc844f76e54ba222fc55b6a3",
        "completed 13857 d6f6218d0c84dc14cc8ecfcb6f9212e8d8fb09e8be8fb207d786fe306120cd0d",
        "horizon 14640 f35924d2945ec55dbfa1df9d073acbc89dda78c372521474ed88a408996677ab",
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
        "constructed 527 1de6f856e08ca56cdfd5a90eccf20ea4b95da9f632ef35d130e3b94356e6740f",
        "constructed 540 79aa17ef244ccd616c67281565372079d4840547a67575247c884047b2ba462e",
        "constructed 561 60784549101fd983310f03d09c578f4de8cc5791f3bdf9aa9f414964ae58412e",
        "constructed 566 5a77cc442a5cdc3de8ff988add2711397a633a05c785fa5ec99ae22eddd00490",
        "constructed 594 30f6f3dadef8b252422c2459da5712a155696694c6485c9de7052275d7965a0a",
        "constructed 600 2a1d0bf072d69e21416cb1eefaf359a58fe97b52840dbfae0616a4832cfe20ef",
        "constructed 660 85cd7ac67aebcb57fcbbe280bbadd73cf4a1fcdfac122206e473abc54e1c0e38",
        "constructed 720 7e523cc04a38f2f3551bb29104d13b8e959f86f25d2d3c629fb5496fae52cf34",
        "constructed 780 07ca80e811bc07ac1c4e715e59f6bfb879b6cc1742649037bf45daf51d5a8504",
        "constructed 840 adfab457d8b25c545a8ffca1c20beb1c8e6ef9409de8eeb75898dd457c67f8aa",
        "constructed 900 7f9f69c3be190889849f8964a2c3e0faba5c308d6d48560fc4953dde35dbfbe0",
        "constructed 960 09097375490ef225cbcc6b90c4d3c4a993c20dee5dcc0790bd6e552b4e804184",
        "constructed 1020 996d12c0ebd7e96e66f09e15daa3a462ef98f13251dcd9b625a5d7a562145fb8",
        "constructed 1080 8ffffbc71962cd769bd3509d4a171732c0202017487448b3107700ff07aafd46",
        "constructed 1140 34227d32a70a124c3f7bbbddf28bc66b985414888c68538f92b5949ad113b789",
        "constructed 1200 fdd863c1b91640df5136e6f4647253193d37155dca4dcb426bcb99e36401436c",
        "constructed 1260 6375ac5b51030e78d8d199d800c3cc1b2c1870863a9766ba34ba09ad646ab245",
        "constructed 1320 846d75550bff8a0a9319c2049dd1b03ecf09c4aa4970092eb608f32219bf3022",
        "constructed 1380 a5b4a1ed43516367e603595d64f638de4c0562309dbfa5d6f50a8c013a240a34",
        "constructed 1440 119192ecfc240479079a68d45fc38c381984a4ef246da4d8cd2ca8963439211c",
        "constructed 1500 69c47a447d41afbd9a26d1b248f4584b41c453eee328ddd697e99bbbfd728ee1",
        "constructed 1560 2d7f1612e5d39c9aec31d4f27a189845117eb933ea95cdbf5e8f91ee43a979e6",
        "constructed 1620 850438d69f4774da9b2ed5e877e7b97dcb0e15c7d7b9e6b84a31a3897e5a4756",
        "constructed 1680 fba27499ac0d467b6f72afb6fc055fd2acc39264202e33c4017f676cd824b17f",
        "constructed 1740 1e9448ef5f61e34da1da2f951b39091bc0de6628fe4373eb7c3106476ba6dcab",
        "constructed 1800 c9b417654b36476d7f1363d642a15318108b49e15b37433d6b2da8fec5a29d53",
        "constructed 1860 790bf3d3e918a8c927c55a56d73a648d9d77c54d46c8fcc3a9834ac0577da90a",
        "constructed 1920 7664b43d4fc62a11b8c174970e343624fee667d5241c1caa4cbed80db5d40c4d",
        "constructed 1980 b0ea2f73accb58e822dcdf1bfb4cf90f768c585da4bbd76b2dd05aaaf18a4c6f",
        "constructed 2040 3d7dd8136159358cc374bddde9cc347301f64ed4735c3d12af93a352abe10896",
        "constructed 2100 3328de5eed3dc77169efad3c6012d31d6974da5a1e0854c4b33c56814fa59a65",
        "constructed 2160 57b7a5210e6a1ea5ebb2b2806aded6d0cdc23223ae8f37a9efc6fe8cf743d37c",
        "constructed 2220 b1dbdce96bef5f406e0f7a2efffa856124f29613b7732202201d9996dd87b4d0",
        "constructed 2280 617e2f1f3478ac9567994b1ddec897ef2489117ec6ee24de7e9f7b10732f79df",
        "constructed 2340 32121ca26d5e8d98259907945dbeec636862380e75c71cfba127e3182d508f0f",
        "constructed 2400 baec499cc539a0f163f4df41003fa6a74d4854a60633275dbf00a79753a05bbf",
        "constructed 2460 b4b20c092fda6d596b4f3e8c9a400a191bee5819d97692282813379ffb74f929",
        "constructed 2520 b573c6106ab9ce17bbd522784e9b9a459fa5e91886938fb96bbc6c95b2e6f296",
        "constructed 2580 94a79147c93ff397c8d0ea74cbbb3fb60e427825010632b9eea3ee700db75354",
        "constructed 2640 31ff26959b6eb72f3d175a5f60436ad995a414fcdfb8ed3b9ab34ca98bdfd01a",
        "constructed 2700 ad32761800bd6a19dc8caa75969d5f9fcccdea88d43114efaaab6a287487503a",
        "constructed 2760 bceee76973fbc1a36a548d0b3ffe116732d163363473c75189bce15372090a71",
        "constructed 2820 a3e5f3bccd8faf62b33f84d91b2aefc4d54f7e8c0546a1ad4f64adf63e63bae6",
        "constructed 2880 bb65f14e649415e0860121a66d1d319a1d6252203d5ceb8dd40dbac2aa8c377a",
        "constructed 2940 ed0b6fbfa04dab524c7a1b69ce5f0a2f93d5eebda7d3d30f67f1904c7a54b02b",
        "constructed 3000 d9b861272ea628f64c8c76a1d98997eb74c529dec9670d183caf43c5f7ab6803",
        "constructed 3060 a31003ad3a791de6911a9d267790c040cb6ce18c7a610e84f76e4f3d835e3e49",
        "constructed 3120 e3a447ef54aaed874f83147ce6edc5e4bcb871ff4521b39b925c8b4e21d35adf",
        "constructed 3180 63cc019865e49038ba77c201c77fdd00257ad348bc4d7c2e8540688c00fc53bd",
        "constructed 3240 a2dc308e25747f1e98dfa528fba0f64ec79e4fbd03ac8b74a366f5378e0bb861",
        "constructed 3300 474c5f84d7f0ba593a022d2dd66539888a4374c39933df501d3eb392ab70326b",
        "constructed 3360 7a060cf0dd47e399d4c23e9cd4c7a379110997954dac98509ef80c7884968676",
        "constructed 3420 6801facd52abb5383d2664b3d19258111325ac49bf2c6abfd6ac0afcfde2ee86",
        "constructed 3480 387d020ef26c189a603793991ee04e33d1115365a6de84b25b0d35846cdf2b67",
        "constructed 3540 e0dcec17e65d97cfd38c6114f30caf3c658b5d485d504e2e80cbb8ad45dd0c99",
        "constructed 3600 cd6706fd7be80e4efa458f728c9510f74a0938174e13e70143eef9dc5b7a253a",
        "constructed 3631 607a8ae53676f1712670812d33a4cbadd242f0b6c4f0279c6a0ed05468f7d0b2",
        "constructed 3660 6003719a1e6f67d474a80e248b454982601ceb20f3855d4cfc35b50fb97efeab",
        "site 13251 2ebb1327634522d24f76cd54a2f7054370eac885ea4639e871f816cac5c9eec7",
        "site 13260 2dcfe870b9438788ea2718b42d9f23c25a1406b7686765ff581025515d4d9467",
        "site 13287 5f00255bb76272f090e5ca56d1d5f001ef900eb676aea04f79d7be48e72f7fd0",
        "site 13299 e62262d1867146538b04bb57419867a6856deacf84311776f39e557c514f21d3",
        "site 13312 2841fe8d66bc89051afa56722c99cd751297a97d2a5beef7537e37448496ae34",
        "site 13320 9660c2a5d80b368ac483ef0b7e747030ad6bb01e9029a901741b5a2058b9fe0e",
        "site 13331 42e14c02edf466439eb46a56b21b9722b29a399955bac43d28b2a7ceca18ab1d",
        "site 13356 24289215c44288b3c7f0792d376fb06fe5b8a52d0db0b925c79a365e69942660",
        "site 13380 3918f6cc928779f97b21f9d93cb66385223308ee0100ec87e3d33040a00ad6da",
        "site 13401 0babc74f571814ca91da497a1b237c338dbfa10f9ebbe755a01733a31e0f6f66",
        "site 13410 e905053aa5ff944e0017eae53698043e27c273bcdc58dc48868757b1d8ad59a9",
        "site 13415 f182bcda7fe7b46534883ee30a573d99ef1bb0b5b2736882aa2dd7bf9d179025",
        "site 13440 c2ce5dfa1fbe921171d9f1677667c637498eb3388cd11fd682e44d4b1b0dd131",
        "site 13460 5ce9692fb405501e4452c1838bf504726e64c3d0ee8a293260e419a36a9f0500",
        "site 13477 5e946033a1ae960a080bb4215f83aeba78e2f052db07dbb00c92899b173eedc9",
        "site 13482 58c22be5d5cf1f206ec18cfef8c677a43cfaf6c673917b821a197b0d5f1497bc",
        "site 13495 2e82cfeeae00ad0fbcb5e74387dc356501e4ca17ea5236f9a4fe61ff28386e58",
        "site 13500 2cf706484da3b3bbb8985b970c3512428f8a2e3b6166e418bb4d8f7cbdb4d1e4",
        "site 13504 9e98eb8622f6614d4c95f20b9e8d2a71a7242986a3914295d50b34293e1c6371",
        "site 13548 920face81e7956376f95eb87d63c1ed003e24d05c839cab351254a0ac97fe2c8",
        "site 13560 0212c79155238a863ba950efbf4ca752ecb165c3518a1861c836224c4fcc69dc",
        "site 13582 00ca5c60efa1d69bfe3cc6c34f0df91a172ea2875081416361cfdf7537957328",
        "site 13583 30f27536fbc8767ef5792a6262a84015d61a32992bbcb2cd2f6ec4e4fb644030",
        "site 13614 cbb9dfa59778e977a7662549ef6239b4b482ab9daeeb26b68b9ad1fa0d2b4dd8",
        "site 13620 2fca5150b0345447f85940fd295f9503773165ed531ae28f15727925384576cc",
        "site 13649 8db5cc5caef9e603af66518c954827ab696b40d10ca09e9d0196fea1bea8dcc2",
        "site 13665 84cbf43055bbb73e29ef29f8a29990cd147526d3bb85262637b45e125ed673ef",
        "site 13678 a613c7348f47179c315a12f03448c8c2095b68a959a1d7d82c2082ff2f93444a",
        "site 13680 15ab55c23db8a089361271b01c509a54047668a93849e449528fff068b0aeb21",
        "site 13699 3c3e59b042b5f61209e2832d4ad3038d9987efa59b2f31dff0c22e4c0b52fb51",
        "site 13723 cad20a2d06e0a704dd2380a5daa60b7902628ced3e4599a9cdc2f845988cefe6",
        "site 13740 3778f474bd2c5105f3e2bd13e92f963f5704e98cd53bd647f2d25adc9bcef6c1",
        "site 13744 22c9d4b99d45e6cfe3335e76cb66f64405a1ef847b83e7179168aaac96c425e4",
        "site 13756 a3722c4af76f402100cb0056558c80725be11a8daba442fb1020dfbb534ef529",
        "site 13800 6d78a54d815e29ca67417afd07a7980fdb02e781d30656d7f1b1df01fc265015",
        "site 13804 bcc4ca2af80b7e6c7c6e133c6e22706dfc3ea65ede13900645aeffc22e8610bc",
        "site 13807 56b29c8d2839b654032d3b28f5f57e2f69b02bdb3a2654e02dfe21d6bb75ac37",
        "site 13855 a501bc0d48f43aa22fda491db28670ef44b5d4636d4731744ff51735f6072b7a",
        "site 13857 d6f6218d0c84dc14cc8ecfcb6f9212e8d8fb09e8be8fb207d786fe306120cd0d",
        "site 13860 e1362c7fdad1384a4c6164960475513c50f0d41d2c592facc596d01af4547454",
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
