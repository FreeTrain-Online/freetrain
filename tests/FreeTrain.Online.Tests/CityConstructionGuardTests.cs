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
// STRETCH-WEATHER re-pinned the hashes from minute 3600 onward (when the
// deterministic 6-hour weather model first transitions and applies the 10%
// precipitation dip to discretionary passenger demand).
public class CityConstructionGuardTests(ITestOutputHelper output)
{
    static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    // P7-29 seeded trace milestones (catalog fixed/variable completions,
    // the development site and its completion, rotation and horizon).
    static readonly string[] Milestones =
    [
        "constructed 480 7ddb5f87dd010a7857f504a384698c961234deac0490ae045d278d724325fd2f",
        "fixed-complete 2302 30e501efba342486bb861a507550ba58458fd4167f6cf076ba8616a23c7c2abe",
        "variable-complete 3631 48e9b6e9f8f03799ace01e6e36b893f4b9a3c1f07f5986242a66fed63a79fb20",
        "rotation 8640 44b442b49182166a8d02dee3c749e1f8d61d14842176d3f24f3dd3570d9b5048",
        "site 13200 9540bb4edb59a897c8e30cada01771b2e5433c9aa822a9b3cdb5fb00a2e0d534",
        "completed 15092 0a23e3115fc0e8442ad3d96df2b9bc760e85168ae4d770db3bbc702f93cac275",
        "horizon 15840 3a94625cb2852ed4d39c84f44821fda339611fa8d73d3e23cda2e47ca771480a",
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
        "constructed 3600 29a8e8389f7086195b8fc469bb8b4459d5a2c6dbd943dc21919340a60c9a0911",
        "constructed 3631 48e9b6e9f8f03799ace01e6e36b893f4b9a3c1f07f5986242a66fed63a79fb20",
        "constructed 3660 f3fa3644ef5631c2ce1a353b1ffd2dd23fe87c470db7b858e99b4ce22f91540c",
        "site 13260 f75a7ca65c26f22a2a6cebe0e2f7dd2126abd36449dc7ce45beb2d455f10a128",
        "site 13267 8df2f8e918efdb76f10d693d70de623af61ed6597da3b333a34a0abd5b6bfca1",
        "site 13284 7533fb4ba7b199a3d4df09a5d3b85936479e9dd5067355680a2d5e3d9d8036ed",
        "site 13297 7414ceb04d1215df8fc45bee5681b969ac89ad8fe2cce28a0627787ddb73c9f4",
        "site 13312 5e26ca8c8cffddce38e6401701d59703e447775f677d6c7aa74074e3d716be7b",
        "site 13320 14fd4ebd8e0b5d47d8244a8e34213bcd3873da8b3d6e1898dfd676066679bb40",
        "site 13354 22d4a8985f5aa212578788ed5fd5a0295d7a51cfb6b83239f698f1e75c87e0de",
        "site 13364 21aa69d1a352220204cbdeaac7ff9c0b1ab449366e949143ce4d05a4671329af",
        "site 13380 21355f49c47aa6fc442a49d12513450be225b95f81aae76504a796a41dbe88aa",
        "site 13398 f96435c35d1da2ab02b655de97a9fce65cdf765ef49ec96bf5c73f4891ce2d81",
        "site 13411 930d01188d5f4c96b25ab7a3586cfbba4c3b90212f4ff3e6b5246f7e13e37486",
        "site 13428 89a11078e97b65780d1665e7fac26b508442b84bb0e52f464c92ab8a898e115a",
        "site 13440 e9f6d846c6d7a4e6c8a58b2915d371dfab4b71b158d307ddad66515e727b379a",
        "site 13443 b379b7de744dcb55d9a4e025fceff70476e704f3a3b10c0bf0b7345ba82df425",
        "site 13495 5782a4bb9e6c6d1711ccd3bd00cb3f821959703e11d2a0e82c763a4fcfc3aaac",
        "site 13500 d42838e74a33504ef60d4e4c9d05c9c6bdf86c27e19ac669b474781e82b34200",
        "site 13502 b45061c3637482339f523556a714d50b3b5c759e842dc454cec9a318abfa662e",
        "site 13505 1474e7774dde62ffa915a6d601c299aaf83efdf60e03d72b6200a71cc990fb08",
        "site 13510 368cd66e8138515d35ad9f85ed98ec5a1ea836b655ae2bb5600eba712e147471",
        "site 13539 4e01550fd0ae5f6de407e43487ff0a26ef97dbdc65c580d328a203d5077da7f0",
        "site 13560 be3a5b8532203fc63e5d63d35148d8e1d163c324daaca62d35d5fd41d6a87434",
        "site 13568 72e8083050728c6a9479a203714e655951ffa6c3b8a51950827cf7268b06342e",
        "site 13600 73847aaf9a6043b8d82623fb17c2a1c092b8129bbf246b160ba8bf91d2303dc4",
        "site 13605 35a0cbe3881af71079c058dd1b65605fb161ed100a649317640dc8b0abe51450",
        "site 13620 0589b142da7b23c50d798ed5d32cfbccfe2ef66bd3bba847dd74f6bdd118bf5f",
        "site 13624 bf9ff9541bab65428377fce6b6f4d5f261e9bd96aad219409bfe005800f93222",
        "site 13651 6fcd5c3115dd6ddf7f08149be6ab26dd44a1ecf40382d6ccdc1dae441a5cb647",
        "site 13678 d95a2085dd5083c8fcab133ef5edc71cfdb6aa3261c037a70539f2cbb8c367b0",
        "site 13680 7dcc243e8e5d3280b8ca5aef70c4cd72a77eb4d97d70d24092bad62d8656ba29",
        "site 13688 ea4c3b651d7e347b7c9bda724be5e5bf38e72b90849913614c111740cadd2ef9",
        "site 13693 ff8ee4cdc8550d482a96f762f1244ed46c0a502306129a862fe66015b4350eef",
        "site 13725 2959962e21b6f486ec0160669ec7c9a68d1be669373bfadea449aa799cee5155",
        "site 13740 c176a8b1080589b840ad2dd3efef05972cc1c298103a9b5cd14cfae82cb23346",
        "site 13754 790d5b9ccc13deec56bbf8020b4f19b2f3e3ecdb0206d026730a17cae3f7ec06",
        "site 13769 306ce0901546826e7f1f4bbf8067650d3f1504938eb123c8b358f39cfe5e500f",
        "site 13798 215b923869a5915526ed912e05657be371e458177e6b16a8f85d99d6b5e14fe8",
        "site 13800 d9dd1af8aebab38bb41c59cab623097c4539fe329d330f62bbbbaefc95faa98a",
        "site 13807 790f7a6f021dea38162e7e76d4550c076704c7ed58a3b49a2b0ae3d7a96877e4",
        "site 13809 adeda72bfcd3a42b8987552446a9c5a46291d2e42eb8dfab0fcbf9d6445c6954",
        "site 13855 be23659849504a6885233cd66d9c99af1d027a8be4d7aaf12a2c2d5e4bb2eaec",
        "site 13860 06352099d07b7e5f96ffc1980b718525a80cdf3e83e69cad11a871ac10dc7a27",
        "site 13877 b7d362d428a9e7a68be16c79bbe4b6ec550b282cb1d6c8c2dfd2880524be4b67",
        "site 13905 3dc11dd73e687c245430d603741861ae02f5710085a3a6fd8b794559d0050a74",
        "site 13911 d1ec7c0e8fa14d95cc2f5cc62a4d712865781ca8197ac2192c4b4a46757e66d1",
        "site 13918 5863fec7ab0c65ea076a92f38631ac428f12073ae5af68a10121a2af5eabf3c8",
        "site 13920 8f74507d29e2224dc714b6e830a13e6051f3f13ef1ed4d7a22a6243ba3b333eb",
        "site 13960 b40fa480ace0fe323710f516271469d62b3b4bb707bd6025698c652516acd98f",
        "site 13974 f1a1b195fad267e6cedbc3d8aaf229ecb0bf22e4af5935e15e5c5a097ecc9ff1",
        "site 13980 20c9a224267612589a93b8920e9d6da861f6c7e9c007542d0064f87cdb874a6b",
        "site 14017 b24c6c1ab2fc1177b94b81b4648094f2d7025a2e2f39ad0befc11f2b335f86ab",
        "site 14018 c2538e1de4ae084bb91b7ab1a94fb7202c202a4295188319d34cf28346956e3d",
        "site 14034 69096aa90cd95759278ed7a0fbe455cda7cd869c2c2445b66c0456b402360792",
        "site 14040 5d7c69392c7a5db6c66a36505b647ed91534005dc6e2cfba18feaefe223e0567",
        "site 14057 70a44a8a3a863d023c799ed6a73941015fa1ff0fffa53e5941f55ee8be46f341",
        "site 14094 a8150f5a975ddd091c1b40f11c356da749d70276bf3315dc2f9dc2f92d5eedb7",
        "site 14095 4ee3a3140d1dfcfaabfe2ae7c0eb003e018e91befb02cf798ac28f467c5fada3",
        "site 14100 9a45f828cd8fda1d8d38be4229a1292e0dd4a6c5a3e13b23853aa5d94075d4d1",
        "site 14128 1fa990ddd67590f27b03e5f3a98ccc7f3aad79dbb554c42c5422ecb9867d9b2c",
        "site 14135 3ad7a6cd70eb5239b7a66c7838225dbcc19fc698683708e565edd3c1595f3d1b",
        "site 14160 c63df0c910d8d91450ed6cf2ff42bc28c7c19e3aaa5c69e1d2adb6b0d4f34e75",
        "site 14162 9aabed835c131af9d3a60cfd7e2086fa14081eb76910f3932fe1f325cef67a5c",
        "site 14188 cdf7de8d6dc2a2502a95b4ff33ee2480e4382ecf5eaf481eb2bbc2069e7dadb0",
        "site 14202 ddd3230d20ccf6ee67492630b1bb9f378fe7bb1fc23742074c6cea525f31fa4b",
        "site 14214 9c289309ad6c9c584fa6fc3e8322a30c23b72bda04a5212b92abb51069a43069",
        "site 14220 6be7026350b90a4dc0eca1f016206178018f58f3f9ea4575d01eb2f538c6d184",
        "site 14254 a8066fe06a2260becadaaa575c77a9799c78928f0331a5ef0dad5277ce8615f2",
        "site 14262 90262a9f14d0c0e145e4c268cddcec8e80180e88aba3285cd0d0c3cdb6b70f34",
        "site 14280 983fda4ae58a0a7b458ab7cb7ccd8be76a248a706ab5a7447e7f0676957eac44",
        "site 14303 dfff857fc048aa8abb64c2b344306c3a2c54dc88df64516d8e8a62aed5a36424",
        "site 14306 49a16ec05b3ee0f05f3fc0da93489e5aaef6b0e61702b6ac3b67489567a2cfe9",
        "site 14323 d628f2c7f56f2d8da23546631a3992c85ad7834867f8e3d3c835ffe9f8b3e932",
        "site 14340 30b08d517f403333969b832d873bcc44e18bdd5a1c213ab7ed060922edb2a6d9",
        "site 14353 e5cb592713b653f3e99ec09e3fa3f53c39a06b65c0453294c53bdf61591dbc4f",
        "site 14392 67de0342629ff80fff129b9930cadf07bfbd01d5452bacb45bf86e39bdea9d89",
        "site 14400 ca149dfb6ce8428f037c756f38b738612c63e59ffec92cbdf01b2971c3d7a72d",
        "site 14413 f31a540ad345deb1a4f55b553df33d4e58c6ea663eddaba93196b4351ba276a7",
        "site 14453 fbcb618f83ed0d105fa0628a5e6b562af25d5752d186313e945a9224d95e6cad",
        "site 14460 4b09d3111aa017fc4adc1755f66cbfd5973bc05b5bbf86e99ac0ddb14d53d786",
        "site 14462 b0965c3a26982fc2f0f84105f37b8d6c726556e10060ef8bfaf19a747b4427e4",
        "site 14495 70bb6490e8b9500a3026a27278cef0de8e8200cc05581a34a40a3dd2b2b6fb11",
        "site 14520 4d48fbfdbabf42b9ac582f93a64e2659b92557350a9d76f96d529ccd849711b1",
        "site 14529 bf1b90d5ae6256cbc5a4f70973081928476612e7eaa2691bfa76b18f8f3bee2d",
        "site 14551 9c54fd172dff1204db0accfda9cc1b64f38dfb20117bf5b6c139263e254d4dc9",
        "site 14565 53bb3d40371007107d0ad10aeb289cab2c7ead5b18a43da7654298d68a5c838e",
        "site 14568 01470c67e13966058c14849ed53bc98e8e19712d5960ae7e573fd4da50195fbd",
        "site 14580 967fb6ea07c1d1b74911b153643fc0a790574d54c1e1c5f5e083e69155da3597",
        "site 14611 f5a1151636f209580cf05fa0a9bc8e870078f4a5bd132deb578f5b82c576ace4",
        "site 14640 094ac3187574cfe9e8522d714ba7d8889859b767acd7a8cbec11f5b3390d3ca2",
        "site 14651 cbf46700a930b00b8c5f551a1f9f032ade20386a22c1df7101aa4eabfc8025c7",
        "site 14681 713db0f84ee53549c63425448f6d4c85ff4cf255a2cd121d049d0cdc67a7a43e",
        "site 14685 0f113ead531648aa57321c8d3e7058b81799e4ff9888b9e838c488000a4a2afe",
        "site 14696 9f4b520000083e5dd7edbd6f311ebbc84524d1fdfec5b293b4ab5bf0384fa68a",
        "site 14700 7c41b8519d806f7f3f72d77440168691325afb89d86cb83e92c9bb39c82d83fa",
        "site 14713 58fdb2462978a384b8b46c795aafc44b15e9290c681dcbc864092e554edafbe9",
        "site 14721 278ed27377823cd528e0ef6529cc65e113a20b41f85e62655eb96e791a28160b",
        "site 14742 8e4adab96b6c03fc73581f657ad80ace5dba84a9f46c42087e934a60764300cd",
        "site 14756 90f36fc99341e145790ba9965d47876c071de3673939e20c93c9f20632a6bd1f",
        "site 14760 11621bdd4cec2a6069a5a5f16477e63a1342e451be7083b528b2a1e2be98a591",
        "site 14762 38bb7f592bdeb20e6da6387607fa57be08dac12982bfe2383fe804a84e53abbd",
        "site 14768 cc941c0087535fbbeb18f2078cb2e40115596b76942ce38e477d6b5081e1582a",
        "site 14782 60c3aafb9eded4eb41b70f488f851fac3a08bcdc5abd36fdba8cc588056de862",
        "site 14783 b3a3bdad1bb82a9809edbc603a34257ab2c1e7bb3e232df188797bfac51ad6d6",
        "site 14797 98b47eb67342fe74dd8e9be4faefac2e9545cc20335a689a619e3ee9293130df",
        "site 14820 d4884be4572e3eee9c609fe5ab90b070a70d67999db17ab38c1fa7e1b56d2175",
        "site 14821 80ffbe2c293aac43eee110410b11bf04f768cdadbdc4e457343ae65f22b49535",
        "site 14827 8203de0166b1237d91c6a104918e1295729b74e0576c4b363d29f4dd04c7a115",
        "site 14832 db4da63221a5bfb1a9fab5ff67a6c18c2f1a0e2c5e9b71fab6bab7f78995c722",
        "site 14836 a63118089fe1747c950639cdc2a18788f8147d8cc11cf9d8b6f1fd7a7a65aa92",
        "site 14842 831a173fad26acc227d87ecbe15e472701f793d2fe89babe961ea7419617aa5d",
        "site 14869 b6329fbad23e788f23044cc7d0b009cdcc858742c2358bc11b65877ef2f83835",
        "site 14876 a69a3a5ae782c0b2b438227558e7c3135869d1c3eb9b226d85b00f415396fe70",
        "site 14880 e163390dbbb8d461b2b034fd087538e6c30de4c2b6a57912b8e6b9c98cdada67",
        "site 14890 6842a8eb4ed26b00197db17375ced6b82e74f44d7121119e53651e3b8215ba7d",
        "site 14896 8eec9323805d1b04c40e2397ee3d6799795d3efedee028e456e4caed0754f4d6",
        "site 14897 d3410477465c3d8aabed9183379840443f32d9dad6145adcefb22d0535f6ed6d",
        "site 14907 8d16497e5ba47802f877d00683cdda506f7db929719d9d9f590ec39db228247b",
        "site 14929 02b15b813052a14ab5609cc8681b895c56a444b0fa290755d8dbaab469f10dd1",
        "site 14940 08d632ed572176d75064b7cb67dfea6121db3d1287efdc44acbe6fe43eca7e77",
        "site 14944 c7781ab1c3ca8ce64796eff2fd646f899c701ea1c5945b4a0ac92abc98644fee",
        "site 14951 5cfbbcf516ba73ecbe3be5343db0d4d9b4fe90a704c38d14d5fe00f26abe9049",
        "site 14983 c6b7ae731d1154880141fb055ec17caa357da82c4e33bdc3a03b21d90cf79ca3",
        "site 14988 4873e1b51e7f008b22f59047f75566ff75d4cfb121a0614bc46bb5a47440cfdf",
        "site 14990 639a8cc42cb2f4e61bd43a5462c7984f37b1872997a1925791a27ae36a8250fc",
        "site 14997 f54058958d036e465f14ec82314b015cd503b6b4ae80dcb8298f65f88634b5c8",
        "site 15000 c8d3d53474b1250f8b41ce130d7d16303722dbdd17e2a1263ee3c962ee739c5f",
        "site 15009 5d553da169e88d75f3a7bfcc2939c0eb20bb007b58dd7055ac7158fdc5d5f73a",
        "site 15011 00ebcf03d4cd0b4508042c8a691eec9dad4af0fa767245a85ef15e625b6b62d3",
        "site 15048 bf1bb8e90801099932251136b2a97c488afc604ede3d9b27fe2e6d97e8bce87a",
        "site 15051 4d38bd8bf419d0e3e218da155df3e304f305bd432b53b3ee7517572b894a7b1d",
        "site 15059 9192b38246ab4b13f3913c10c9febda6156b979b3e402bdeb24f545d84741a7e",
        "site 15060 ad82a2a2777c3a741d85c7c1c6bc6a784789d6e34ba5896c5c4db80919d6648f",
        "site 15070 fac2daf3d642b61e01ba3cda8f99e561c87d55bb61a7070f175e72e307d818d0",
        "site 15074 31e59a60abbbd2b382c9e6206696c06b151185d2ee9dad5824328b44f3db22b1",
        "site 15089 956d84ef29abca9d2f7b928834377c95a436a3e7e03f95be630089536ab31703",
        "site 15092 0a23e3115fc0e8442ad3d96df2b9bc760e85168ae4d770db3bbc702f93cac275",
        "site 15120 89bf3170f9e4f6f21f2c6af681ebf93075808b9b667444a16e5fbc266903544a",
        "site 15125 19ba388932640bd2d1bd1e9dd18d6b52f532430a7362b007026071b456bc471f",
        "site 15133 f8fb8422c4f5ae52ebcb49e106d93bc39f25b8a61a2104494f58beb44a49dcab",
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
