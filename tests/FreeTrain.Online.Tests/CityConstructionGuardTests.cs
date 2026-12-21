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
        "constructed 480 a2534aff6f705f06e4cfa7e59723a18cc10f2508cdc0aa46c99fee77caf735d1",
        "fixed-complete 2302 01f49eb3021966c341370df4d17fca25033d5477b5e65e2f7ba8b160a677ccf8",
        "variable-complete 3631 c3d5dee097e82ecda8779d656cff83d0273a45e79b939189285bf9de248ab40e",
        "rotation 8640 b924b29f612b57b90d7f272a2ec43df647207286c7063fa08ffbfa4ca958c8ae",
        "site 13200 1a18364e4bfeb68f941dd8ffd81008eb85bcae3cc170b17253b2633bc1eb0fdd",
        "completed 13857 a799bac0f73aa60a231d4c1b6b101bc7b72ef691f1c3aed25b746a33f6d11a8c",
        "horizon 14640 97525f51f8c24710f8ecdefa0e39d88eb0c259eb5c5e3d99db8ae5fe2d0eb1b1",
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
        "constructed 527 a378a03371db4797d00798f02b4d6921a60f83ec2e472c580a32ebf2b7304525",
        "constructed 540 4c34b032cf3b14708fd6d9a063263549cbdfc241563e81325b2444eb20999505",
        "constructed 561 bdb33b344e4663a33866641cdb18b34edfd893705bb2aee7630661860a406c0e",
        "constructed 566 eea9abcfeb0920f629503197ed74a0ed262eb6b3dbc109643259be08cd6a529b",
        "constructed 594 57155fbb43409fa1adf7a5791c71dca5d08e815db24ae323d3713a241a2aea49",
        "constructed 600 2057a14eb1217bc0cc54afb03d79bff986533f6b79b560e6da8e7b56fb099012",
        "constructed 660 a88ff16d6ae3385218eff54839ca81c63f97c0b39d030e2ff283580cc1cfd9e4",
        "constructed 720 2c962e5374ca2dc5a943e16ab03c835ad17a269049586ce83095f17a566c6f10",
        "constructed 780 debd2136ad718fa7c1e020f94ce9f3f7de32eec81e4f48295f10a1fe8fa36bfb",
        "constructed 840 abda91d259794d756a86f2b234093dd046c4bd4424c97771626a33c3ff1899ee",
        "constructed 900 e0f8e77018a39a87a9feacf04b71d6c8dd1879f42dd6cec9d72facc00a78e57f",
        "constructed 960 69a6fa6b4826ef452cc665d624c0724b26b5ca79a7298b9a79e0d5bb91e5e81c",
        "constructed 1020 c874d0d9818fc6a8707f1dbb05a0f2d1a377d5940a0d6abfc486cf9f389f1d3f",
        "constructed 1080 27b47493db606f62cfcd53f0c6a6cc40a2d4322c161c8f9b755817ea4a166d08",
        "constructed 1140 2f6a2bb2e009b63c963240ecf5b1539ea4ae39108676a9e0ea2375c9dd668d4b",
        "constructed 1200 0b17e962ead8f9c63b350d0d997c8282eceb360c0d3ffdfd2e20fc762cb72129",
        "constructed 1260 b6e95cfcc8d58b9b770224aba33ba6a3a0084e15d193194c7195d9f5f651368c",
        "constructed 1320 e78c718f0ed341326a70c834310afdb7e0eb0e20c2cf52c687f0a04d58c23351",
        "constructed 1380 20c8938c009051f1722cb876c9f54b860e683cb29ab634bf04849dfb13cf8d93",
        "constructed 1440 ea2e48398071d8a94ee9c2560fd04e0cc2933907d2119b3a8a8d3c9b0c9596bc",
        "constructed 1500 2876e2ee42aa41d3b0a6af48b3894041563bc590a728109f656c3664e9fff336",
        "constructed 1560 ac6361e46279b57900b1600eead97ce8c59c5270cd04c043d92cd5d1f313ae05",
        "constructed 1620 3c9a9abb2f3eea7b53e04fd187bad05942bdf34931e5564720af98646090bd26",
        "constructed 1680 90432b6332bb26f927792128bb825b344c78c4ba9ca29b830b4c719fcb0853f2",
        "constructed 1740 7c925d30dd66ecefb68dee240a0d802bffb61a552ea0896f3c5053768aa2ef4f",
        "constructed 1800 cde47e9f3f08f32f357e42da226782a4c43c8a269fe4e65c11871ce20e07d690",
        "constructed 1860 47ad58518300e31e7648b646839e9220eec5e9a7f6c9773c969a8e8481aa4999",
        "constructed 1920 0b989a6cc3db4357ea89aa0e16b5e3230ee02827dd90929f47ee58c7b5ef892e",
        "constructed 1980 68b2f781d2ebc00df42f7ba116665586af11514142fde4bf13370c8a47b6bf12",
        "constructed 2040 da8007f675da3e75d478167c16abfbdab39658ccaffe2011d7c208b185d398e2",
        "constructed 2100 2ab06eecb3c59746bbed6e65cc94d7772e061198434e5df12b5d70f8daa5872f",
        "constructed 2160 50772c704cab8f625999bcbf8d7bd96f7f2bd23a1dd700d1afcc60d5c9161946",
        "constructed 2220 9389a0da3477b7f428421ab85f3bb940a836f01d1a690e9ab9c4ee50723288cd",
        "constructed 2280 ff250af8037610ca33e0f3ea12547d180cd88c749eb4a6bb066257b28d2d9189",
        "constructed 2340 a2a296fd7faa1a56a8f6ac56acf0e6fe34ffbc5991efccc0f39559da23fab1e8",
        "constructed 2400 78c2af647d36c5289aca7e7b0d49f522927866da35a1e0cb1daa5922b139a95c",
        "constructed 2460 9968ee6b2fb6ea61b9776fdf98eaef61ac3ca5fbb04ed58eee181de5569916bb",
        "constructed 2520 113d4116af52fec7ef69d668507437a51c60b29579326a2fb85508db91bed625",
        "constructed 2580 5136b47e52a65b296a0bf397f4a8ae0055ee9af782c6fd22d5f2b475c136b1ca",
        "constructed 2640 057b56ad024fe1cd95e5047b97d965383c28522986f27070f0faf75f1e845a2d",
        "constructed 2700 db7a683f438df00d60ddf2cb5e6fe046b38eb9a7421a05f2cf760257ff0346ba",
        "constructed 2760 b5037c3c4dd72e81f2d5b39291f24df678f2cf8b2d9616aa19ff8605e5a74555",
        "constructed 2820 aa8376846ac78056a0e42fd6c3abbc584e75a78e2d0f4c80453976b2481c7bbc",
        "constructed 2880 9e18c66c62da0e2f914f444743358a86cceab6f9df2136f744398f148c10686b",
        "constructed 2940 33914e5adb84b0ca933a46371a8bdaf3e77c518f9d4c73d815cb108218123ec7",
        "constructed 3000 d139d52120b9f34b4e6c6b7d7ca3dabe39470de69db886b2d36f3110e2c877bd",
        "constructed 3060 09a4d6c738b4e85d4dfe05853cbc9940dd44ea2b12ba750bc9a056b02f662836",
        "constructed 3120 a67e4f565be6061a438cc46b2163414749b8951969e75b069cc1a53c7ab3a91e",
        "constructed 3180 85f8115fcc7b546786c2f0b72d9b8957d5d2208b9043f67a45ef64f68aa01a7b",
        "constructed 3240 5cbbb1d4b87a50d2301c6a6b1f51085630a5a275f32f4e2a85527b5d3c9d93f3",
        "constructed 3300 67b1d7652c655b0b882c66b9a78f69e5c79adce0c6be2b1eab0aa0fcc944c2ae",
        "constructed 3360 a8b7e72d7c6841a012ce3a07562b9f5cd7b9bf95f1927cc6287d24c55a4582ea",
        "constructed 3420 a325ed78684ef94a6450fc5e9d4f11281f6efa9d5eaf903bb8f64f89baa49234",
        "constructed 3480 5d4d45bab8a6a88a68a1fc5b00d8f6c07511a8c74d5dd216990e4da1aaa8416f",
        "constructed 3540 39ec7e7b51e2c13820f1bc74f11f1a8709d1e3452e76f349cdde803df2fde392",
        "constructed 3600 c801df8b954dc2528a790a2d6f3d243e52e7b5ad58b1b69d6c7be229748d2114",
        "constructed 3631 c3d5dee097e82ecda8779d656cff83d0273a45e79b939189285bf9de248ab40e",
        "constructed 3660 c5d534b419f0007ef29449d530c76c7d8386f723452e3d77ccaa920c2146fafa",
        "site 13251 828cd88d1fe4782bb8a79c1f1bd10a6434c1dbd337c9de4975dd0740485fd8ab",
        "site 13260 2abd54bc021108d5530921d18cbebdd6ed2e58be5693d8baeb1b147d301ac96d",
        "site 13287 ccfb513ea8e2f8d3ddf8cebba325e2c830391fa868124ad79b734fe34cd4ab56",
        "site 13299 965a276408d47df2aa0aa40275a81e6ddd0dd0b605af16bcf97e4b8814f9270b",
        "site 13312 e2fdf9faf84be27ae45c2d0fde30edab384a6f21789893c182a93423f8c2c318",
        "site 13320 e2e41a8333d90db622ae723d9975fc8b24b815d241bb65f7f6ee68e559712973",
        "site 13331 1a35c926251497096cc9aeb5262454b8dde89edc6614cb7b653fc9d8284644ae",
        "site 13356 841ef391f4b38237e69b70bfd930440fd2c4702e32757aed82918e99e110246f",
        "site 13380 a6bae564ff93553a2e215ad757aae3e5d69e9a669b477faeea52d7b2e59875f3",
        "site 13401 6e694ad5b2cc9e6283d3b91b0eeb8a48f0b3b0e75c531f6184fb888b05e0b141",
        "site 13410 ad4d7a5f3076477a3f4a64a3717c59af05edf5503d0c97c88ee4bc6da50c2993",
        "site 13415 106dd651e5731657ff93def14288cf0d14275b014a298beb92c2182bacbff0e8",
        "site 13440 81ee77deb914f931118d1165cef5d3e6e5eb33eea6ae7fc65e40966de7dacd6c",
        "site 13460 dc0b96928858aeaea4b6e3347c01047e551d1c07a327b85478089f48b3e9d524",
        "site 13477 28acede20283b40724b7cdfa620e7d9f094af374223e5e5df2e7bc0156c034e0",
        "site 13482 ee029ba169847b1bcb3c2193469609efe9127fe5632d37c618bf839b31fec8f7",
        "site 13495 70d4468fbb04b402a35754e2496859e4c2083789dac2338115a7f87f073ea8c7",
        "site 13500 f18258bf1c00fdc4f827f746780d1637c1e9bef12019b573ca85544572f0f77d",
        "site 13504 a4f20860d1b65cf46c5d526e627f1460744ff8a5239e48c3eb7a15e51e12a106",
        "site 13548 d9bff0ab8600b7dbf445fe1825ec1746f8e0a2cfeb1f2a5c0ccfac5970bfd2c8",
        "site 13560 272b497ae805c104ba5a381851d6709895fc9d52e99ca5a2eb4c910b02a6f190",
        "site 13582 78de2a21464070499f942e6da1e9a5fa6564f6486050496a89aae3e081fd5593",
        "site 13583 c08dcb82e9227f1a06ce37567d3d6623b122514aad0c2d1750300605864917bc",
        "site 13614 f748ab34225d5996d6a58966c662262e56352d759e5a513270ec72828ef140dd",
        "site 13620 756aac343be7f530499673e598a3737df7b928a7d44268cf29d4baa61796d3f0",
        "site 13649 508d2e82ff2c1ba7b8a95ff2dbda2342d879315f647c7df15815d24db39f41a8",
        "site 13665 303a905f397e9d68ebd1f57c59519e01dbed099e0f1d5f0a3ce16556ffb197ac",
        "site 13678 ceda236c2586ee6592de76f4cfe9c60c104b6499c21601c4e976e21ae26775aa",
        "site 13680 513eb3b82a6de21ad10326846143d1832948bb609acc83c177a3ef96e5814bf5",
        "site 13699 dde57bc2f632994ac48b262df0761d67d9a8fb358c88003b346e6147e7fc7673",
        "site 13723 62b1ab3b4961f32ae00bd0875394b3a3dd3ca96fa386b6439f20474dafeb9573",
        "site 13740 61747a5699db3c348f4f2608467fa9bbfe26d6b5ff9e37ac5e90c0231de1ae59",
        "site 13744 290c2f91f443b16843c93eb97d4fd5f43b2ad2e66a900d283553e0a2a6a1e1a4",
        "site 13756 88c6dca2e75f87ef2c5fddb4aaa4e325d07d371d04c35a4645610d408a33ab6f",
        "site 13800 3f4c31cca6b79d8daab255f6f79b092a64e39a423c3f95f4c1e9924528da3ef9",
        "site 13804 cb9ca9e538efd49ba52b6550ef7fe92f56520ee8fdc45edc6887bc090e85fb9c",
        "site 13807 e924a4f71fe2fc7702472993d988f661663fa2fd0994b86ed5384763223033a5",
        "site 13855 06485cdcbd60175149d114d4a9ff1eb58fdf69c82bc15b43b35abf07a8b6f617",
        "site 13857 a799bac0f73aa60a231d4c1b6b101bc7b72ef691f1c3aed25b746a33f6d11a8c",
        "site 13860 52ba5cd0106a60cbf13f29b0725d973710aa5f8ec18045be74d440574cfa5d35",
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
