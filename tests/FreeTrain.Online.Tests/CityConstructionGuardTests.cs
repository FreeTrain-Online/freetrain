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
        "constructed 480 7ddb5f87dd010a7857f504a384698c961234deac0490ae045d278d724325fd2f",
        "fixed-complete 2302 30e501efba342486bb861a507550ba58458fd4167f6cf076ba8616a23c7c2abe",
        "variable-complete 3631 b2b87cdcd96c008acbbf5b34843283c71caeb0034d9f765f3fd41fb06037be7f",
        "rotation 8640 a563c8f06955ce5dd879947a0efaa2488e748305ef7a4788a78c7a69aefb533d",
        "site 13200 9ace724490b795ccac31f53bf83c24ef9b64994e50d78b6266780fb541224b1c",
        "completed 15092 94e01e1ab01ee3b035224e8fd4cc8cdb06bf5b818d4237d8bfa174d5463889e0",
        "horizon 15840 cde614e6fdf36a075a3d9a74ec90a84b7256a0922ec046d7013cdb50dc6006e4",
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
        "constructed 527 8f1045ceb88ab23d9517a7b1ab029904b28488bd0f83e29080b88c69851f64fc",
        "constructed 540 09182090af47ce3bfbb08f476366ae09d564cde5ae79940f8f25b5c65b3b7003",
        "constructed 561 b250e3e24adb065a98b246129c0ad75a14bfdff57773f731aef89679a57ad5b6",
        "constructed 566 d84388451461202562d6476729e4b20dca684537229ea3c09b51598667ff395f",
        "constructed 594 fb10dfbc21befccbcc9b3f19b4e67ba95ea2c9f53e6203e62f7cda8365144e15",
        "constructed 600 2a71afbc8fc97c92a731e4470ee92415b8ccabd8d10c591ac68b0d324fa97cb7",
        "constructed 660 9e02b91e5e94b3ec78e482d7ae531977de531050e6313f0ca4da2283da1d0f96",
        "constructed 720 583282ee1173a15e78d549a77a61c070c75601a3ad3aabba38d1b37c92de4fe4",
        "constructed 780 c189228727d476ea7bd6b16b1bba164538081f81d81aa19a0ce0c5296fe501b7",
        "constructed 840 0647d13f0ff1b8227a382fb9c85dcc29cb171eae49f3b351ac0add9035c82f55",
        "constructed 900 7a9b79e1e4f645af951acdfa7af77131b7737024ff60256a1153adab31249aca",
        "constructed 960 7bc236bb845c760221e305d9ee76a2b46fecd9c9589826f13c257170133c29e0",
        "constructed 1020 8f573df93b694ef98d641aa04ea01064875582363277164e16e59e0dd5d64622",
        "constructed 1080 5c0bf2b6240d6da989854a0bbac389600638da9e90bec6a92f8ee2f77a513c3e",
        "constructed 1140 a8270a055d36ad1b0a1c0a8b7c8c62e0163467e19f99c803aa1453a76a838fc6",
        "constructed 1200 a14f3c8786b4a2ee05d09e22ac51a2c584431870e53e8f566a3395d1daa81e00",
        "constructed 1260 6da0aae1dd3d153fefdf1292861dfac687486b8381772cad347ddb5f610ec7ee",
        "constructed 1320 33a0cbea547a779d2adce65331ccf2cf13811de1032970f7c3fb03191f7a02f6",
        "constructed 1380 bfa4885e519f819aecef4360f2b6de9e9271470a4d29c79b11cea6bc9a443dad",
        "constructed 1440 b35fe64003aa1a68dbbf3559846eab5cc9a5a3d9381840a660fdab5837cf6065",
        "constructed 1500 3549e8f9cc5c551b98b399e275cc4e46eb879065e8c3b051e7158697cef8c19e",
        "constructed 1560 cccc5da2d63e167a80eb84f1b7c06e0397dcbc25eb2e739180a14bd13b6de503",
        "constructed 1620 919bf8b2d3d67eb8aaabcb7d3fe7551556e003277d866c95ffa87f9ffd404624",
        "constructed 1680 698d930b90cf7f58a6a0246899a50683ddb5e0afcd3a5273154a82086af4f556",
        "constructed 1740 6d0356056119dff9f8ec6d96773778a394235dcbd771b29d088e626e64b52940",
        "constructed 1800 403dc8342788b7db6942d45566a73567a342d62cab99c1274108488869637b98",
        "constructed 1860 eba2ce26bc367b56b92586659201563f5e7e1e5f73c2f7ec8aad9f7d468a3b24",
        "constructed 1920 f7e207dbe3522f0abf6f55693ae0df9fdbccc9555ad699fdf27f985517af4eba",
        "constructed 1980 a6a9d69d9ade74a506125c4bc57baab37400c40fd85c2e84f38c7157763b0566",
        "constructed 2040 ce40b8af24c39b05444c79a35cfdb91a7ad5e6976cc135d2c0cfcc2ded8494fe",
        "constructed 2100 6d6a4126e6b733b2f704f05aef15b94af53ff0810a704deaafd796db20faea03",
        "constructed 2160 b48e1c62fa75fb6600a3ff65262e260d356597c7cb963590f46eec806f714a53",
        "constructed 2220 58fe2a5e315e2ba0ee2d037d2d07c5b48f7187de44f8bb5ee6970f5e4c58f3e7",
        "constructed 2280 ea7b758bfb4a901799c6c406c4aa3675ced98c597bd3063405912f6d8080ae6f",
        "constructed 2340 39aeed645a8d55afcbdcd9f43d28f6789edbb37af20f1033392efe211eadb513",
        "constructed 2400 e7fcd58776b8095d518a61a4d6705aaf7075d6e0f8a7dc2567e99ac4df462250",
        "constructed 2460 2d6c308ac1db450befe4d87634580763298ebe2de24e1b70360813accf059b73",
        "constructed 2520 6b56ae7a38650c7eabe13bff6e8c15c5941a0477fbfe2fc55acef7dbbdb282af",
        "constructed 2580 d38a2f0ae7e5575d390bf4409bc593de1af4a6dd91245b88be4e6f6d20c37039",
        "constructed 2640 1bde8966b33de19354b2e6b555bef73cd37cda9f261153eb2a074aa32ef7e48d",
        "constructed 2700 efbd33ac88e17e916b3542b6dfe406f9d88c7315c7d7c45dda1129fcf99f528f",
        "constructed 2760 eecbaa8b3dbf464c9bc7f0e54e02fb64dd0fe89c44f3a471f5ec966dfe2597fc",
        "constructed 2820 b4f0f9b29b9c5f1a9a4ccb777ceb5084369b8f2d462d51130585456c57d3c3eb",
        "constructed 2880 a7f30d282bd60e8ee9e08a9e64f3651f74a810ad42355dbae02bfa796b9a41b5",
        "constructed 2940 35f13ddd74b8133caf019d158c764fe97d4c2ee861c055dbb58c60cf69e18aed",
        "constructed 3000 7c2ebf22aa0b260609d5095d43e9919b9ceeea382f61e5ba258e27f9f0f643dd",
        "constructed 3060 4420f5fc197ded00cd047aa1045fde5651fbbc89b4fa6d196f8ee28575ae39b1",
        "constructed 3120 b035593bd7825641e160fd9724dc69b8585f305c9099b3a523a47aa2d2e2e091",
        "constructed 3180 7342ef804d4a94de1fc6e172806082fd168aef947ac19d266692c4ae397f87ce",
        "constructed 3240 be5489417998457c80c9063267ae0a57ee46fda9522441fd1eb68e28b85f9abf",
        "constructed 3300 f09d0c8bbb517210713ffc7020ed2597dc7477d0696054e40eea5d509393fd0e",
        "constructed 3360 2216939b984c6d084d7a82443db18e6e8478dffb94f1fff90dea3a8aae96eab9",
        "constructed 3420 d3af0b8c9f0b6652ab91de846e059876445a0543a29ff06e5ab0b8a6452dbf12",
        "constructed 3480 20d7b821f9571a01da987f0c0de4247ffb79cf58f252755860f5077c28a45fb9",
        "constructed 3540 4cc9105ba265b81705df3b32b4522d24a0711532c352a294e3bb3639b933d2c9",
        "constructed 3600 4c39940f364d950a21af4750ea3a8a85c40d88565e944ffb8d71d56946842bed",
        "constructed 3631 b2b87cdcd96c008acbbf5b34843283c71caeb0034d9f765f3fd41fb06037be7f",
        "constructed 3660 6dbccff2a4842d4787defc0e923dffa0784eb3f5b44f46592ef6a33a9ee82aa1",
        "site 13260 550dc63fa8661f5da209aa1ce28a8030d68fae4d1bf93d85e8d2717ce42ed753",
        "site 13267 e81f9a3e1a864ce0328e0bdf3ae78adcb29eaeb16d2f7a840566c3e9763bfec2",
        "site 13284 613b6fb192338e50d65064c4952a4fd2ee071d6276fafe03fe8ddc6ce77d2ae0",
        "site 13297 8a2ff0db1d94d0c22e4299b3f921f1a41a6ca184ea63c00e5d414b63db087437",
        "site 13312 e920cd974dcc19478246ca8eaa5877ff2823ddbeecdfc988de8351899fcf24a5",
        "site 13320 a0d11fdc9c215a4c23567106998ff20352b6398c5e1a9d474518cd4e0d01a305",
        "site 13354 bc7264d97f719a822f226a4f4608eaa232368b1f6ee3cef4a5352cf24b394acf",
        "site 13364 a194ab859215d782990986dcee5e056c9ec2dfc6852742baa404dbcbcbec268b",
        "site 13380 7ba83f247b826235cf5075232fec73a3bda22e92c310f81802ebc3a922132ce5",
        "site 13398 4dd1da75be7e984398956e0f3f0d8a9a8424c52e6701fb77701893a26a5e1797",
        "site 13411 da6430592aa19964afcb7bd79dabcd8f5d1b71908ff9a61b34f45bdc1687bb42",
        "site 13428 ba99aef2a99e3b096a4407d4ae7204563deb5fc461c1eaef364a54a96e3b8a43",
        "site 13440 af6081bc8ee639c67dbe32425027691a881cdd0e2a125a1c54ec0838b2f04198",
        "site 13443 6da2f9c436f156755b0bd022a716af29526f2b6aabc0948c1cbb7314871be30a",
        "site 13495 734ea96cf9b7d9bbf2e31e8f8c25c508378917b3845553271f1b9a85ffe2fbd8",
        "site 13500 3ec81f886f471ca8bbfd6838d125593c3375ca63084230a0e4eff6b3d83c0554",
        "site 13502 ee36bea2947db07e3900a03f6ced039b6f2166cc6e56f4e529055c26d615710c",
        "site 13505 f5315978f46440e4b189064876af0a0924f2343cc0628b2eda3bdf6c4a42b4c1",
        "site 13510 3f111c7bb6b83e54cca54851e8fbf2504052445bfe56738f452971d9cef4e0ee",
        "site 13539 71bc5f6e6a1d2fdefb80ce58086e9177194520f80987e12b81a7ce1aa19a2b92",
        "site 13560 2da3cae7e44ccb5df22077adee5f13b50e7252a190308cdea89f1b1cea9f6fb0",
        "site 13568 0be747e0df52a659821e266a3dfabc84b38b4e75480938003978300843733b46",
        "site 13600 1bc53b256f21dba0298fe981302b4dbdee19448f8a420d6882d1f11ca66dfa5f",
        "site 13605 0405635edc928aeedb74ba83b70c0c751c9fa59fe513f33cb054d141880b57fb",
        "site 13620 20ad25ba64a275ea9e35cea678a60b9a1c07297e07148642823f58e15dbae089",
        "site 13624 53703ccc7134b471bc4b2397f3acdf2c5a6d5436c98928361fa466b41d81b011",
        "site 13651 5e15c382c6019801cb4f720291830ee012858687d9319a3c43f7000b7b1e087d",
        "site 13678 f64f7c2671b60a29e64efd123e1567144e1baabe4bf57df4d31e2f4319b628bd",
        "site 13680 c5e872951c378487f113eb924e3421178125f8050826bfce632810931b392a55",
        "site 13688 85484ab5bd1ca35fedc126f4dbe7b8744cf9a5e3e35d8760f75141104b3854aa",
        "site 13693 10f93574e3887fe12dde5b3ff5a21ccb2c2d54b0ea5bce218a27b36381250d47",
        "site 13725 6c2711585386e1800c707b915fdcb3704b34290bda338de02fc59c3adf9f704a",
        "site 13740 ea9acae2e76302123d44be614c0e3cfe1e8babd85d503bbae479ef3f536a210d",
        "site 13754 ef13cc69db7f6c98d3bf5075969d323f446b3c5e19d87e0f3ce89e2fd0ef7869",
        "site 13769 6d906605ac80e2887048db5fc689eb6475d5278af1c3df1946c70ba507856cf6",
        "site 13798 82c9c825228778a665b2f364e262a3441977da2949e427e4bd4e2086cf79bc50",
        "site 13800 5c732019f3da48ac1e9ebc791f65afc682cca6fcf6bac210c7b9d91071f78fdf",
        "site 13807 9db294fe85e26928f6eca37723a52e89c1cabdce96c1453a3d309c32bc3790d6",
        "site 13809 99e34155864b6734d074439fc1595ba646610064bac6d0a24ed0bcfb3a43e26d",
        "site 13855 6261f92e77f9ce11e26f4bc87ff76216a608b201cb095a83115148f071475c83",
        "site 13860 ba9c80e6c0dc0925e8e85f64318204c0165ff3e531540e3eb9ccac3b8447e1b7",
        "site 13877 ee7756b6ed8a4a80dc2458b1b26f1a6771a4caf6293b64362477507d4cbcfb54",
        "site 13905 b585ae074f96e5554b7b70133a8df893c516ec237c5b15ac36b14d5cf4160770",
        "site 13911 f7d34641e51ba2a53198cd349738bb7f19c0cfc8eb4497c505d7250134e56266",
        "site 13918 3c3d899962681ec3dec6f80b8476c19cbeb16d17a33858bd2d4e33afcff116c9",
        "site 13920 68f9a874ad583104aa21ebe2310e6f8bde7e4901121c888cd02b050ff37d8f34",
        "site 13960 6d4d44708505a3b4f0240968f854cff77b4f75f0cbec3ef9e110606e7bd60605",
        "site 13974 ea53ff74d1e953477df11e412f080b107fc9305475e0757d063cfb1bb74cca2a",
        "site 13980 ec25f4e37faf74345086e0db4988aff388ce2e2939cccbdfe66540ed0feb9c1e",
        "site 14017 53a3c32dc5eaa55ff830021efed4065d508ec35858f7244b55b88bfc9f5942f9",
        "site 14018 5b47445b85e176490210e03dff36d67e25ba7bfd49212f5a539fe6bcac39936b",
        "site 14034 000c43e364ef60dbb2e6d38d5abc93e2c8e006d991184f42c04038cad2ae5822",
        "site 14040 479f6b80b7c47693cd3b2619b877cfad08dce974ba12daa123abe24084b8d517",
        "site 14057 a025853dcb2560a8415f5f375f3272ed3cfe62b15fd7d88b1071b070f5c46614",
        "site 14094 12cd62d01da8edd15b3db135bf66dd33dcdbde9ced9fbae8c24cc4e5092642b3",
        "site 14095 b4e90e7f69eb121ba020c8791563e875ca4580e0e9cbdcb41bc5eedf26cbf62e",
        "site 14100 64baf9101a931d13f3e10164d14007ba2b2d11f8539c5f2f77e24d7dd9848567",
        "site 14128 504526c35017d024a7bc934742682ce0af942262e89adfc339457dfc8251a3c7",
        "site 14135 d717f32225c1b282b15f944def0afce26a5bac241c048fb59623321e4527294c",
        "site 14160 97e7c0da0003a2452fdbbf086294cadabafd695c0f42ffe2deb7af3daeaa48b4",
        "site 14162 df45202c62a6a4af006e2faa912a633b5c97671ed84aa5bf7007f72e0e2967c5",
        "site 14188 b1f5b48b3ae312dae1d45d7b25de1b49c4ad82efcb6733d2c88e804ddf2523c2",
        "site 14202 3d6811483776bb9d8967bbfd76f26624088a36fb844d452b0698f80cbea0f1eb",
        "site 14214 214a46118ec34b32a9f1613ea73c77cbc81aae8f2525ed9721e3618a846efbbf",
        "site 14220 4340006d009b54750cf743de5dd5f752843796d798e5fc02228c36164c58e347",
        "site 14254 27f563902927e1b5f882214acd1871bfc3876b81a64ec727d47e390bf1b37ca8",
        "site 14262 5b77d428cca00190424969aa27453d565abafada72dc77df20f462844931b12d",
        "site 14280 b86483e2d3c19b8bee6d08ce7fa98375c1ca09a812d765655ccb3579e4ab6ffa",
        "site 14303 6c1ed173634bfd8f358db0660354a1591e7f423c01ebbced0fc52d3b47ceeb9e",
        "site 14306 5cd0d17a60afda390b284da1623a617f7e41b86ebc3d8db566145718850bbe3f",
        "site 14323 9437cb2d55b5b818cde3fc5a45d68ea47d375360079ac500660ea2ea0791c673",
        "site 14340 16e202202b8ac6681ba7908c3061e5558e699ad19da7e37f19c1dfc0014d87a4",
        "site 14353 49808e99f40bc078bac485b03998bfe6d7ab8ddfa0fb8b1a390a3b478676eefe",
        "site 14392 e6108120cbb84976f460eccb576d2d3885f5bc1b326a8fa54cc16de7b8213e05",
        "site 14400 3a9c33d4f2b0b93e85bcb1b1a9e657518b253d39df550812f9a7beb233458e4e",
        "site 14413 f47d7a80e2ecdb4523bc050f003fd793894e238ae34a67dd45707ffa42362ffa",
        "site 14453 7438497691ec011701d1809dcd50ed538b452261a61cb4a09f0bf719148fc262",
        "site 14460 f240ddd4fa5ecd96bbce3f57feaf41e875f6397b84ef2a201f1af92c35f35ed4",
        "site 14462 67af53b251417bf5fc0899cba7aaec4a37850d289c0227fbae931f6e4d8db249",
        "site 14495 6cfbba9fb99a4fef534ff7ced8351a5e6f02e5e91991ed51da07434fc8d9c7b5",
        "site 14520 d9d75653902fbeccffeb494dfe734983d2150ddf5a44a4d04d6c25b2f8871a43",
        "site 14529 dffa4e0b6349aad9c7b7cf6f156031931ebe81c2f51e5710295937f4fcaf7809",
        "site 14551 2fb7754b39808abebb2dfe15f346c2e25e456ffede41ee0fdcb823d62d839ad4",
        "site 14565 8a212b1448da1e5397dd2b802f174cb4ff0ff1be781b7b524fc843fe78cc5afb",
        "site 14568 0b460b63bdf94b4df7f253adeb6a868f4193d74960dc5ea3b24c0fd32fc0e789",
        "site 14580 89b2fae38a32041af8247188e47d861bd47f269d0bc222a6ed760f48ab23aa93",
        "site 14611 26f1ebfac0f89d2d342366a1b70dc462db0c93a1f37d052dab4f3b226c3bb470",
        "site 14640 fc3f04b437cbab545163535f307ea7e0199dd0fce481a0e450e211297cae5a21",
        "site 14651 fadd73c2cfd02e249f781c8eaf255dc3da3b81633144ed03b632042e2b4eb698",
        "site 14681 d173b3c7812a7abfd3245210e9d2ca83b031fe8ff33ba177004801d47fd3bbc8",
        "site 14685 aa27e22cda005dd9ea0c70928895a13d633064b4399387dd6ecf7c7b7dd50c60",
        "site 14696 feec84aca30dc53d13405c358828dffbd973f078f39dcbf0a59f311651f4d4d8",
        "site 14700 5e1cea909c72a2157d523d20190d300a63c8e2f5f12a991ac4fb4da1b9e7287a",
        "site 14713 2c23b8069ace539806003223326414625fead1f50836588df5bc721cd2f26cfb",
        "site 14721 bae3c9f85e4787ac00ad7b7128147120422f8a273eed16675625497574077e70",
        "site 14742 a67ba5557da71e45857f7e24d5cb0fb73f4c035d6b29498c9066813733fc7602",
        "site 14756 65e71bc36b507b65009aa929a4377439006cce1897dff558702f4176ec45eeb7",
        "site 14760 cd9d417ae19de3518e20dd94f0a22a71313ddc11caa39c81eed404b29b464c68",
        "site 14762 426e946a570d46024a4dfc334add06718914a937278b3fbcff1f455d9bc2ce09",
        "site 14768 708ee4d35b8dc8700b1951af392bfce7fe1a820add2978ce428056cf0d0be20a",
        "site 14782 ebeebcc7b1576bf3d828b403fe6f3aca5bd6782e2fdd1eb0fbc1e920d2d76f79",
        "site 14783 855b45f89e57e66c5a3bee1d5f24b370ac011be4b62b5359c46b30195332e9ca",
        "site 14797 7588bfe7042896e25c2d5060b357fb15db48c51d08417d612e7f1782dd58e729",
        "site 14820 9f1c20f39e99e86453bc58c304d06befce18701971595cc1a5d93ea99ee23b4c",
        "site 14821 0775e027d08136fec25d0c3afe68b1388203329f1c5f9f222d4dcd1309d30828",
        "site 14827 c9f68c00785d78952d7fa9b63da60e6d8d0d49802437399a017b77d3a8e899a1",
        "site 14832 9915ad9a09a6cad94cbd8961ba5f07e2630f44f04d9138859f986e3cc974f99d",
        "site 14836 38567f1a153c082221c0e1793cca15bea60f4c35ab3b7e092c152f915f11017d",
        "site 14842 8fb0e35cdb5d0cd9eb04d2c7958ddb848a4e8defab3b29573035dcb722341254",
        "site 14869 03c69a3ebf1cc37d95cf2924d1e6a4cd6d72a427a4573f95ed9e234847875cad",
        "site 14876 3e8ef1463568745889753bec96295979c5e5fa04d0fd87b8d2e7f2048c30e4a7",
        "site 14880 8726ebebec5db076afcbd700f547716c43a606176c1fdcfe0b5984fbf8eb004c",
        "site 14890 9c849def713304ae44041a7eb1b053b2836e002609b29ba7911633aec3507957",
        "site 14896 e13522b640125196f7a7132498ced8a4b4828dee8244f8b4c618fd3db8a6ee25",
        "site 14897 f4a484fd8e26847885ae77b5240b1ce542abd9f85e5af0367d36717b16a01667",
        "site 14907 974d5aa2e176dfd1bd3146552265046d679c98ff50718d29577c7e19f4d6d491",
        "site 14929 5ee97455fd3fa986e65b9b6ae6b6166a37a677fadda32873b32dd115d2b01f73",
        "site 14940 8528b5b5e9559c60591021259f9cf60032b5679eb96d024d5e99dca4912fdcd5",
        "site 14944 00d2aa5922e9133ed2fc139d124ff824ba101260c767f8f68ca44eac7939029c",
        "site 14951 0f715d3cca2add88da2ff028e523cbd9af6d9574b05686f0f4bc594c0ec99df5",
        "site 14983 85a0c4a5749654145b013964c22870633b09297fdebc928d584dd1b3b6f042aa",
        "site 14988 2a1df0fb6284c7a262d5f49b07c264e904fc998674dfa5aebe3575d5d421c548",
        "site 14990 4f3ed5146501dec55381c279f7a3e89c707fa525841d75c4a56dc7b99721f438",
        "site 14997 afc8ed1f851bda1fa8ecc67ad027b9c98290df0afb04cd71faf9c0c028c31026",
        "site 15000 978ee47075d626d4f0153b96c20100787625cc6bcae1923d1ae355fde0e5ac9c",
        "site 15009 f0a4117ecc1d1a5aa49ea1a7fa998cef89440377354784af308e124660ee6104",
        "site 15011 043ad6f294195d81b25ce353666605335629f48a2afac30ac4b220cf195ac631",
        "site 15048 0aebf869c2a4c13d81c5ae0711092b03edadcbcc7b1359be59dc214f20287a54",
        "site 15051 81ea176e6a18a3aa3447d104544b3f2e0b40615ff66a7669004bc92bf2e06cfa",
        "site 15059 51dfdf9233ca91993a33c2d1b3d2a5ccaf8670d871069c0ed7f53445c2d9d23a",
        "site 15060 d05f0230be1c6c68f9699060cb2e146c8bf06856a9421448ff19106cfa8addc2",
        "site 15070 af5df0ea8b2f320caf351dfe956713a3a312141cf913d26365e59ea6e6ba57ac",
        "site 15074 59c327e4c2f727079a59e5ddb0f909cbbb84072a1a9b2b031fd82a06ed0a73ee",
        "site 15089 85b3d3dc201cc752ab127e8e92e35f3a93190b8a9d553589f2e12f082a4ef6ad",
        "site 15092 94e01e1ab01ee3b035224e8fd4cc8cdb06bf5b818d4237d8bfa174d5463889e0",
        "site 15120 780657ee46f8c12b55c084cda1f775164f5e2022cfa28e09bd2236867e5de38c",
        "site 15125 64b107c553fedde41cb21148e7ade63d05ae352c8b3fc8245dc71dfb6c117d4e",
        "site 15133 f86779829fc41561feaf079bf2acd747a5464e7a71b100fe640e6a1a8638f9d7",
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
