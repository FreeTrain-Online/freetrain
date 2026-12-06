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
        "constructed 480 949fdd4a9f1801571eb8937c66809699965a1a4038500003f9806241ee6c6322",
        "fixed-complete 2302 72b17af1c4611a0ecafe2165f4811a379c516e9179944a7fef67ad88ff0793d1",
        "variable-complete 3631 f44ca8e56e40c576208ef9391069e7f3b96fe1189c4d23003d872b5aff998c58",
        "rotation 8640 d857e3f45afdbd42e0991397e43983c498ba92493a724017477ec333c833f398",
        "site 13200 dd60c5ba44bd2c9a8a5d38f631eb16f19bfb0108e688f9b6ec8597d0bfe408b9",
        "completed 13857 6375054bba162f672b1dfa850a29f4883534696f72e1d1a9490fdf0c11412f30",
        "horizon 14640 16a42c0a65a21878a37bb5fdd417097b73f0141f6b83aa3df52834ea4a6b7cb9",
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
        "constructed 527 2691ffe046e9b94a40220c91d9c9706bbfb66245b5c02f9b429fec8d882c6320",
        "constructed 540 3b69c7537deb8d8ed4035a6d4b7b1e3b3f395621ef218c1c0d55112a01d4f71b",
        "constructed 561 85d065a5069c507197338d937a87115a0e301f9f3dcb406beb620a44aec114be",
        "constructed 566 51ba116929996f382e5ea4aadf0f470b659d86346d4743384a15be446a93ce4d",
        "constructed 594 ad2b626d6115ca2314f6e4ea9d88ea26578a41c9719af5870390605bef426574",
        "constructed 600 e7b3ea4919d4df1233c62ae3369be274df05c716be4890cffadc3b369265d859",
        "constructed 660 42a3c97abbb33f41461e6db45803c0362fdb81fd49cbf3df526e5a4c6cf2670b",
        "constructed 720 33723d8f65d3234cac3f91b637b796675b3e143f005c724bc229aa2b35bfc6c0",
        "constructed 780 1e32b9f5266d3edbabda53aba8c67488b31583b4d0248d3a1635ce1d74be8ed5",
        "constructed 840 37b9b5155d500e63eed424aa6ff70b2f6b7b304078f53d0953334a526b3499dd",
        "constructed 900 e8681f01c641493f8a61499ca6e256d8c67912543293b5d33e9126106be9fad9",
        "constructed 960 b79a90deae19eabe2dd51683259a7cdddf420573b6abf4411aa5397c0dd69dc6",
        "constructed 1020 5f9a14ecca1545ebd41e34b37150a2d1a555cca300993635635d782e5f778c55",
        "constructed 1080 ed382f16ba6d5efe7f89612d7bdf64ff23d6b659e15f06370f116017711c5297",
        "constructed 1140 4244794dc87efd2423419cdba38996d6e41969f984fc2fec790e88ec385af418",
        "constructed 1200 3b1236b8c7408cdd1b9e65a0a3bdbdd1fc7fca42892f23f8a22db29f2b240330",
        "constructed 1260 d2c0a4ba847c834a030312a7d768282dbc53dc6549a7b77f91f367538764e5b2",
        "constructed 1320 80d88917071f43ef62a199ad087a84caaff2a6f74d9f58105c62e7d4c854ef65",
        "constructed 1380 1f062a7b7618a2570ff244a9c52d2bdb36088e475fddfd79abad964db6a848bd",
        "constructed 1440 539a1ab60147cf03510e4f4041cfdcb1ce7c99c5111735709119f0d743e1e927",
        "constructed 1500 bf64d328caf3b8f0c73f793f77e1e96d226a4bd565b3bf721b5137fe83f7d75b",
        "constructed 1560 2b1461a3e30f92e2490c5c68736e337fbb21a4b3baeac571ee73ee077a3ef743",
        "constructed 1620 f881c5c3e0c23c390db52a23cec45a089cee916404ee423c8baa882f376c9af3",
        "constructed 1680 9681077de2db5c5eb902c3635203bd169d8cda0d5d8f2394a357b53f7af14262",
        "constructed 1740 f52ba58eb409d1a352cd66f018355922c443aaa826b3e349b3c1a78f64716a08",
        "constructed 1800 aa6b050f9e6cf9548522a8dc2c6b672e9b425a129b40f18cf6a1b40b75a25d71",
        "constructed 1860 d284aae65b222efec0945843cd57505844ca55c95bb665cb9d0f2ac6398f68ce",
        "constructed 1920 a69ae578fe21e2ec20a2d3c4014e4adca4b493e2f720dfc915999d4ea7568f0e",
        "constructed 1980 3b967e25a8e3b5a8740811a771fced051dc2ae9f6afdac0cc6f92a51c0405bad",
        "constructed 2040 41f065678e2a5e128b54bd17882b4f5973a4e68ae7182e27cd9f90ac1d698044",
        "constructed 2100 f2f7a2628406f316229295c006dc5b3564f55fdd832e5944044c18778425f74e",
        "constructed 2160 4cf9969d437a146d675012458287b553cdafc7ec73566dd19c05dfcf05975ac9",
        "constructed 2220 81b902fbfc87ed44642654befcaef6b4d1bdf9a6a26da9085bca7a0b531c3fd8",
        "constructed 2280 e3ac01a81b74b1d73d57799a2690fbcc76d92697b4cc43a760f29c832b3b58b7",
        "constructed 2340 98588fb83fa49589d18575a4b667ce8891097e4f900c3ad2122c1bf6fbc421b1",
        "constructed 2400 fdca3a5110dd235427518f746b99b9409dac6f39f829ef4ade1b4589d59437f1",
        "constructed 2460 6c44125028d5c18f5001481c1da706e675f749e29ef61b7420ba4796833ebd95",
        "constructed 2520 68e7b736883a62144601cb93f2fcde958fe31636086cca20621493c47552b12f",
        "constructed 2580 8243761d768b50ea93d6eb724a9d75c0cde4bab9da38c401d7aeb41844cb8dd6",
        "constructed 2640 4d64cf413c53223c73b3854286222fc62fe3248c0d11fe00e11e2f65145e2c50",
        "constructed 2700 88f69ad6dd6bac970f792a71573edd80a25ae5d11211c7191fad4fa82d7196f4",
        "constructed 2760 e28a771bf0f2a6e0d64aab2b590b31e4937d84325c2747eeb6a7faa678807964",
        "constructed 2820 ea0da973941a3219981a8de9b934feebef0b979331a6addd294da0a2281d2fba",
        "constructed 2880 0927a8d1693301aec27d58ec4f32df03bd03df5d386f7ffda3b071058dc623dd",
        "constructed 2940 ebed0a0ec9dc9309be3e021fd1f894459e7514fd9cfcab622110b4a410aeb8f6",
        "constructed 3000 b281d91e688e8a3cb38c35cee2079b767e2c6bf76d81aa633b28a90b728f72a4",
        "constructed 3060 c45d8f9fc36f3c2b33c810a737080f33765ba61a7b69adc9ed849ae53ba4df62",
        "constructed 3120 764b4cedb684b9b6536f9f1cbb53044bd5b414cfe0a2916f2021436151d9c4e3",
        "constructed 3180 232249b6d50e448f61cb5824775fcb25779bbc6d7b08843fa4b76f69ae73174e",
        "constructed 3240 b54cd7faff624f8fa47732fb6dc6ba923abda9eba2e8199210142f78d9ae2a5f",
        "constructed 3300 26def1fca3f1664a8c1e65eab84ac46c2efb219e4e545b24027b7690208943dd",
        "constructed 3360 de1dbc5f1710c45411ac3c783aa721786ceea4dc0cbede09dfaf75f272c6b09b",
        "constructed 3420 52fea4bf59bb01c4ee4b93b3df229224d5299deb0544fb463b457e2166f41de4",
        "constructed 3480 99708cd0fc55f0f6db18a893247591cd63ec63bdca62bdd131fe1ee62f293b3a",
        "constructed 3540 84609beb049299502d061b6455076c5215b803247792dc33341a88a7e6d3afe3",
        "constructed 3600 eed7ce545d2559c7b131ce4e28934d7a5ce4d1b413875da43d794e6508ed9a67",
        "constructed 3631 f44ca8e56e40c576208ef9391069e7f3b96fe1189c4d23003d872b5aff998c58",
        "constructed 3660 2c3c259babaf31b453909ba6517f0e1f823bfe6a98d3723d833c713726885e82",
        "site 13251 fbf634572b112208ac1178e573da5f0bd6f79eac29b5f84163210cde9411b624",
        "site 13260 fd8d82214e0b3848d5512f80ef62dffa325aac42c800b67c6633c8955ff1eaf1",
        "site 13287 31654333e4bfd01be0e46a79f944b2e5f7b83229319c29adb0d80c3b2c5e42bd",
        "site 13299 b8f7fa3d37335b648871400299ba269aa42303d3da191c49d2e2054d86c4b189",
        "site 13312 c9660d7342a26d6cd898b21ae9503b54971ee7ff64fd1027954473c03fa78547",
        "site 13320 6724aa7e55804f1a30e8dbf30b67b1397fa552dbf1356c52f4ba3588eac6090d",
        "site 13331 b5b162e6f23874457550817884cda2a2c8e8edc20138345e1f9585e654cf02e1",
        "site 13356 323b584468bc3f505f08033acfebbe1c43ab0010471a3b4ac1ecd9898dedc2dd",
        "site 13380 4ce73b4f21504b16f4d226405ebcbf8556be3cdef463eadbda050dc225eab1b3",
        "site 13401 1b734a82055e73b102967fda76a0d5c9528dacaff75a43636c5aed61538f1820",
        "site 13410 d4bd1d3efae28769eea5e946e249a5cb1e327848c36e367ccdef87f9333bbb7e",
        "site 13415 0086d95900d1fbb4b09764dada64d3555c14cd71f530a43fe2854c3aeb92648f",
        "site 13440 385219a2cd4af3728f526eb955e6c29a297dc1cf90ec721a2c0ad43f10d2051a",
        "site 13460 04d363560a30e714e53d5049d16ae5cc6b104dbe8d707cb381af04ad66820153",
        "site 13477 ddd477f2cdb6b8b7fa3b561fbfaa8ebb6c150f0a4553ef048c0a456f2a312940",
        "site 13482 752d65c6ad2fe33b79d517035e8b3daad353f1561b80cdf454acf5779d548602",
        "site 13495 3cfe12f526eb348c2c9fe7ccecd3ca5bad6ad7c18aad4c1606d07c8ce6b061db",
        "site 13500 7b06906bd10265a46cf4d48d914ccc73492b947fc74897d73bb9c709454fb84f",
        "site 13504 be59c92ff5599eb01301fe4689bac9ed45f258644fcd98a78b60202929cd6de5",
        "site 13548 9b3dc2efc61d65cf08abf7b38c2500f189872065eac597ec57230256964b569f",
        "site 13560 578d41a5704ece8c8f50b0beda0a1213a8e3c13e4d84e7ba51a29fd631616262",
        "site 13582 abd9354c42c5372ef81176863f7b0f520e9fa9ce98ffc85bfea418188eca4a72",
        "site 13583 be48a8791acc5a39f98293694f328eae8fa0f5ef338bd3d240880472ccda54fa",
        "site 13614 19fad19aa16a72fb311497e7f483418b6648c60349f8f1fa029eac46fc9fafcc",
        "site 13620 95b7f39d79658e302633c93a6f6e7a1852bf28cedcf98d3c3496fe4a07120034",
        "site 13649 d0baa13f199e6ae4aa0e961d987c924cef367c76c48b1ce7305ca2418eb27d4f",
        "site 13665 e41ff0d06edd963cc922713ca5c217173c0c66e5e26fac524cc8fcf7cfb4b4ef",
        "site 13678 397c638a353ef1c2620e7376bb970ded9cc97d4100aa711750217b34e9f73c74",
        "site 13680 7949f93ec5095fa8a35eb39ea98abc0256b3734a79b8408a7d32f0ee4c22075c",
        "site 13699 04a03e81371973ed08949f339f34637ecdac7074dedf6e8d6b2c86dedbbf540f",
        "site 13723 ad01482896ef2a8a136df7d2314432e93924d371b2971af5de8f47f07fa38440",
        "site 13740 c01136494787c77e9829db36953bea9238287ad5a6aff322917b4094b89e5f28",
        "site 13744 64412601930d567e59702b7b3b4358f078388a9688113b9aa697f50b66f5270c",
        "site 13756 ddd0770df204533b29990934a3a3cb2ca672e010cb31a2acb753eee4ca917a6f",
        "site 13800 22c1bde097988a5315d6518ad8956a8306cae48edab16f38f9d03c3b1e80a381",
        "site 13804 7a5108167e0eaa728f3efaf52c1923b2885a80342e0c565f6a4c668a628e8365",
        "site 13807 eecf6a11c5a01dcca6a234856cd8f02d31d89b5de3753a6649d10840bdd7b192",
        "site 13855 11c5af9c5f72fd33f247c00a0553e8d001a87118945ea9c13fc8078a8fe55d06",
        "site 13857 6375054bba162f672b1dfa850a29f4883534696f72e1d1a9490fdf0c11412f30",
        "site 13860 55849df27f27d350975b1b45ff80de748d65f2ed71ce6fbb8bfe46bf1f149785",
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
