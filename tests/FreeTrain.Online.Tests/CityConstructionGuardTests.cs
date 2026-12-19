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
        "constructed 480 bb851a29e8b0d576e8040c6a14f841e0e3bb4491e7f50a9d527211acd4f81b8b",
        "fixed-complete 2302 e63ec9f900f596972b7b200565edaf38e1402a6d1934671546b34839d59665cc",
        "variable-complete 3631 4a2a78bdd7850e76cbc15ae5f6b2b81ac108226d5e43156c15168efeaba8142b",
        "rotation 8640 55e72fef06c522d8ffa5e89acd564a58ef1affb0533adf636a75db90755d68d2",
        "site 13200 1c673777840ab0b63cabd8ac6f49744d79e0b77e55c3b4b1675d40a889c8450a",
        "completed 13857 d2ea1764170aa6341137d504a3c5728a69d759166e7682ecb82fab0664a952e4",
        "horizon 14640 d56c9b1e764abc22da5b096d196fa77a385af28088f5f70c6282076f536aa1c1",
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
        "constructed 527 7e74d9c7687c924b7977c2a059b53ee749ceb758fd332afa6b7ddd6db91b2b90",
        "constructed 540 8d42339e74e95b6ad6d512377eaa79d50fb8a6a6afa59222a88f03cbe14f9641",
        "constructed 561 34189047e2dd67fe2712e4cc8db4370345f98c54671e8678db45fc810ace0392",
        "constructed 566 7b2dc560e5b3a970b7a87aceb91b59b0b81a2ad8b3915f1b483412add861437e",
        "constructed 594 4ef171eedc917dbf87404fd20bded3a086d0bb1a668222565d5f8f1c530aa025",
        "constructed 600 efdc22741e772ff84374db5a68ac39188f59efd3d31e4f6c12bf6ba566640489",
        "constructed 660 2faf39f8a0f734c9b7472a0618c121838af4c5a9f1c793d01919d3fc1bcae39e",
        "constructed 720 44e91653966c2d9a2336f5c8c89a602f23aa30bff33aab87da448cbd0814531e",
        "constructed 780 320f88460bfa1635330e538b5f5c1e2f0af1a45f2006b90175dfb6ac9902ccc3",
        "constructed 840 0a6cf1a2bd0493748e268c6a38be9394280300913a8535b506a84b8b222742ed",
        "constructed 900 ddc1e67409c786f30c46055f45c80dc5ee93640753bed8ceb7deb90acbd6f216",
        "constructed 960 819f383f007fe3bb21f84f0136cac2a9e3e9d8c06710b414a1b75ffe0f2b03ec",
        "constructed 1020 73c071a35a86acf75bdc8b1f3069ea7d5052590b0a4d00ea971ac4e723c4d01a",
        "constructed 1080 caaddc6a915473c5a6e708127c171df3dbdc550a3bed8059386b9fd70af954b9",
        "constructed 1140 b6e2cf3de32c50dde667f104eac5dad0c217eced9ceb5b2610a5796038fddedb",
        "constructed 1200 da20b02b12f388d0979d3495586e3d8a2df2a5cb6d8cfb359d715f674c27132b",
        "constructed 1260 40d75a441ac7a6fcf718e994de3cfa1706875a2f45714fcb380a22416c792960",
        "constructed 1320 84a1b94a8c5ef2bff1e4fb23fd8bc434ddd5c8393e7c967b090fb16f854c41e1",
        "constructed 1380 82655884178f6bc223ffa2ecda540b9ffddc1212c04f6075584c96f4af736fb9",
        "constructed 1440 c839f7b66d18a0381d4fb2c41b086aec3fa4e6860906c18d4feadccd842a3ec5",
        "constructed 1500 31fe4b3d4010a99f8792a84ccc8f288ff5e1e09a3bb0c626c30953a158e966e1",
        "constructed 1560 6470810978445a672cd5d0e8409bc0173d01294795c6a935fa6a757082442259",
        "constructed 1620 baeb01b893cd0f729131671df49829309ac179e83aacf21e648d84f0a9b3b351",
        "constructed 1680 17a4b9ff92526f955ad652af60db5791d341603c5f099a19ce3b16e40251e655",
        "constructed 1740 32ac415bd8d6d3406f75c99baf7d831c7660f5fb6d16a91df4aeeec51b9cd366",
        "constructed 1800 8b33581592577c92cdec14aa3dd5a4399678795726b9c97b47a546adb4a6b64f",
        "constructed 1860 277de799da0c526e2438f71a50f2b60e561b1d386115e708ca049884c349053c",
        "constructed 1920 1bff98f6f97103e497c177e6e375bdeae274b7a8f5cbe4dd6df94263099fc531",
        "constructed 1980 3ce268b16f9a1b9bbb259560656dafce45124a5fa7f1a9b16fb8ea78ea237516",
        "constructed 2040 9ff900a0528c9c4cb7879fa2095b5819df8fbd7b19dbfb8ee56c97e1accda399",
        "constructed 2100 bb0887250581b367d76aac57ef71082bd7b50d0691b6f38cbe5b832497de21c6",
        "constructed 2160 7f035e4ac0c67baf249aacb07993d0ef95c530b15a3ded381d5de44471fcc340",
        "constructed 2220 484c686484e28df0435f1a51e84c365dc44829b41fb5fcdc8ea0d3a4dc85d634",
        "constructed 2280 e33acdc21f920d9fae35ed829af792ffee08d4c62c8a138192ec370ac485d0d8",
        "constructed 2340 3d99897d487727ecef03ac3bfad06b16301c8f00a25fb41f9a15fb6ddc1a055c",
        "constructed 2400 36151d350a5fe70d95c162d82385e3dda316f2e474db3778ed55d32356d8d20b",
        "constructed 2460 f6c7e04c23f7bfba955a885a1269c353b0e7a011e48eeda71be2872907f4a46d",
        "constructed 2520 7e1c684b5c9e694f4d3b01f3ef92e6a4e145a2ee925a223b4f175b2db6b0e082",
        "constructed 2580 04552aaf026178826c7b40e8f5734bdf609eaf425d88635d636ac16e862d19dd",
        "constructed 2640 604cd38a2f804d8e511ae65780cba2cbc5903b8672a3a9b421a1dfd7115c4856",
        "constructed 2700 7b7d1f53c60e2da8419039aefd46e0f64fc397677c8e6fe3d72f541cd5873a5c",
        "constructed 2760 9d8e2fac5d0af065fba987cb8b588449bf88bb2fc53b8b973fbd1eb41086f279",
        "constructed 2820 4e972773669c29867a65d502d46f6a56a423afc97fe90726f7fc8607d0f78ec2",
        "constructed 2880 75760f7885f98b41c2dd1c7c862560f2e3257324e7438d71fecc7cf070ca3dc8",
        "constructed 2940 ec5a4ad358b94e714e76809b5cb31d8884af3f1ae75b31aa802f830f8f39f938",
        "constructed 3000 fed539df6b317355feacf06f23081cc588a00adfbc61af528ec0a84194c7729d",
        "constructed 3060 af54edc9087ea74fd2733b273cf591d158eeb7e934303877ec819286cc8a8a25",
        "constructed 3120 2a773edefdb2443eb782578a32d377adf6b32b69425a1e844c7d5161520f9625",
        "constructed 3180 e9504756c944e65c7e7f16a4d8990bba6cf9576e377817ecf711219c88300591",
        "constructed 3240 94f98c4df304af7db7b82a7dce7485afaa3893bfe1512bb7dc0227c4de71d510",
        "constructed 3300 6a28982f11b65d58da38eb8f70e3911913f4b7e895b88751b01628ffa57dc802",
        "constructed 3360 d734ff9a233d340bfd793c24db3a32e2db8f2e096ce2ee211646975043c72779",
        "constructed 3420 ffd01aa5b9dff8e81b976fd5376319385685b7214e9c0c3b7d8d633ca67709bc",
        "constructed 3480 3aa5c876a5405d19091dd8ab5d686c6d3ee37eb3b636b2e7c8884adad0c0cc7d",
        "constructed 3540 042f4bfafbf62661fa2636017d358cc13fb0a03158376687262c336da4584355",
        "constructed 3600 9acf30fae6500cb5330658be10084958bbf8b2d17cebc2ed031ac903891d6f94",
        "constructed 3631 4a2a78bdd7850e76cbc15ae5f6b2b81ac108226d5e43156c15168efeaba8142b",
        "constructed 3660 2917ae834f7afa2399714d21a422aa3ec3e252dc3d4c609a2ea1ef0865d3d8b7",
        "site 13251 0bcaf182ffdf605a2410a9f15ebf52153bd1496ef0296ea913a36f7938275df6",
        "site 13260 3d3718b9d109f0a16183fadc5eafe025247fe1e722a0e46abc2aaaace5917e88",
        "site 13287 61a34ab9859206df5a675e889c5111c0568239ab6eaef9578f5336a4cc1b214f",
        "site 13299 3070435eefd317df22eb3ffe99ab7b72781223ee1f459b0b9430f8cec97cc867",
        "site 13312 14e9cc68841eaa39edb4cb0fb859895e01149ead824301937e7e5d88ea42ed48",
        "site 13320 61a6e9671c101a3ec2bd75e77bbc0900f786bd9842d8a910cceea8e994fb7fcc",
        "site 13331 77d3e9cf167cae6f876adb70575a79f9d733be67de211aeacd754cd1b3065065",
        "site 13356 f2a92b12e6ef4ec4be155d3e3a14328edafa8eeb264a1a219354fa8f7d2e443d",
        "site 13380 951cfb5d83473daace920725f29e9ce56ec2fba990cc7c64644ba6cbec054454",
        "site 13401 3f0f2af37eca108d02e835c55e3a318e53d1bca71feb8e2d30fc733054f7e77c",
        "site 13410 59e36be8ef39f5e8bff53911986caa1a8f6fc293ed05d1b780a557bf3a051ae4",
        "site 13415 7e136b87cfdc9468e252ebc5bd3c155ab62c6735c8257335c8d692a875a876c7",
        "site 13440 ef889a5e65eda47be24fb1bcd3614b0d29228a5b04e9527b5db39b250dd84a70",
        "site 13460 7b123ac4b04b698c268b986fc52f29c78a01834421bc841e747a8df97452969e",
        "site 13477 70d1a03705b92b7ce863b9d99d7090ea7b4003c3bc8a14342bb66dce0dd61c15",
        "site 13482 0f11fd1ea1d1387d81a81576770e686c03a4bff46583a00118db25e92baf489c",
        "site 13495 17ee5e3831727d563680875c88eacaeb96612a3ab3a0512caa8f91e69aed666c",
        "site 13500 4ee82aa31e9bf5dfb53dd3c429be6f57ec50c8cdc12dc26660662b41d765eb07",
        "site 13504 ccae46eb0c6d86fb168851a1a8bfaf8602657bbea4ae4f31f5f5f7d235874f59",
        "site 13548 6c341d060517236289b7c0627e0cccca350265b74145e0182960a3678ebaac94",
        "site 13560 6edf01380b2ed070c268a87757acb352d24db29485ce7c250362f8d96a8e72ac",
        "site 13582 5e0af065536dbb0afe85e389cc9434371e24da2779c338db293603738933e6f6",
        "site 13583 48f4ebef150d1efbe39676b7183968bbdaefb69d5ad7f8cf2a899c0859b248ee",
        "site 13614 68f7a58d067baabecef9acd89e0d5c97663d6906debb4f7c1319103d3109c4b7",
        "site 13620 6ae6c19cc27f5c1485cbd6ac425860fba6f0a77dc7ccef5f395d4c01c2213ddf",
        "site 13649 7d67bd3eb7efd6e42fff34c22fca6525faab4d232c64a329bf4e140d8c5753db",
        "site 13665 9b7f12b61d089f666e766ca135a92eab5a4272a2a881ce354fd84528a38fc0e9",
        "site 13678 51300edad5f43417b9e6e8ed68f1e37074453f62f66c3de468d0b70ffc9ae4f4",
        "site 13680 7515ea35682e88dd49503a32e994ad2459b2e3a1e0313d9ffdd43af53c43d1b3",
        "site 13699 7b0b977107ba878fc91ee4344554d35c6a0368af658dd426541433d2bf9ca418",
        "site 13723 5ecd64e2bba6f4059f2d739feb86c18b8f4a6b3de0982736ee7298287cc82478",
        "site 13740 dd6deb3ddcaacd48ce37152ce8b4c18351369966adf1532d389fbf9912b0dfa2",
        "site 13744 069ee44eb54e2188fa65c0d7b4b78029dc6692b25398cea5f6b1da4fcc68d52a",
        "site 13756 1c82158dbd712c9aa6c6ca418cc3ab9a2bdb978af526ebdd2e1bd42337028cae",
        "site 13800 b0f5c86acf851549faede5e6d118d9f7708a70ab0ea8ecf7efe2ec194a28ef5d",
        "site 13804 308e3bb9479c65e7bbfa7ebadad84ce86ff725f271aefb2eb6275dcbfbee3033",
        "site 13807 3e0749733092eda1be938181932897c1bdd022a38622c8ac1363e19e2a56cbba",
        "site 13855 4f71e4868f09f84e405a652888403c3fbea688e85c6dac3c34265888e4ec66db",
        "site 13857 d2ea1764170aa6341137d504a3c5728a69d759166e7682ecb82fab0664a952e4",
        "site 13860 9fc28e805f24485f1040b0508734f29acac041d2df8d08b7a59a658e20c8f5aa",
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
