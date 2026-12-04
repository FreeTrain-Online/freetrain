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
public class CityConstructionGuardTests(ITestOutputHelper output)
{
    static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    // P7-29 seeded trace milestones (catalog fixed/variable completions,
    // the development site and its completion, rotation and horizon).
    static readonly string[] Milestones =
    [
        "constructed 480 c8f4a5c9e50f950c875bfe15b0e4368793009a4b30e91cc635ceef89f97c2111",
        "fixed-complete 2302 6a265704542de9b4fb42c26a40f5bc839bdb1082799e514d85010873b9b21b85",
        "variable-complete 3631 d68c684954e76ef452563f43175b3ce30bc0bd3664a39f4c2ae3a4f45bcb20fe",
        "rotation 8640 d35625f25e56d66a7ba01fa9fc3b8d6b37d67aee214f1063cd9b240ef91698d1",
        "site 13200 9e0323bee32f31f1d911ba4050e24052d566dfc3191dc093698fa202d95f6ecd",
        "completed 13857 0e4c753f0662cf5c6591638ad44481981e140a89bdd2d2800eb10b4418666375",
        "horizon 14640 9dd8b20d57743ac5eec52063af36f1a8f51a2256b6000623617908f574a87809",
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
        "constructed 527 ba6149bc5d9d709211b42aa38133b6db28bff02e26b8b2413708544e998ed92a",
        "constructed 540 b025ea28737baa6ad19079df36f3bb54e49834b366dc9f95d2aa9938a8360b5f",
        "constructed 561 e883c465798fb17841d6483201c54c41de6bef903b994afa17890804379e1a2a",
        "constructed 566 156daca2fca90dda98a3f8c8809c5fdb87dc5938767dafbcb63a73ae631089ff",
        "constructed 594 acb3c01a0f76503ecb5cda05e776e254157c3a8850df89889eb70ffefd02ea0e",
        "constructed 600 e874b7fb48d3b79d44734fca161ec63b6dd2cf8525c495c23c2dd89225224e54",
        "constructed 660 7fb361ee101727629e5090184d09091ffc8e77db8a371564b326504bd367b495",
        "constructed 720 480b210bd58af3a52b1ccf836ac634e4fe1258922630f35b7cacb4061550c7b0",
        "constructed 780 4df8b4d65b0281c20d7ffe4f308f63e9a04418d7812b34b7a1dd6f38668b7286",
        "constructed 840 cde25fe68b4782437767b86f8dce23f57fd901340e978175c25cb3a57b9c0283",
        "constructed 900 91d333b24de4400556463bf909a82ab3ac81ec164b8bc3237a220695eeba4962",
        "constructed 960 581b8b5ba7cf5f0414b76baa7982bda6e16f6b227640b5651adbc8a9f0f415b2",
        "constructed 1020 a357054c0a796b0a76c427605d75116e20ddfdda27a102c24224dab12b7c6600",
        "constructed 1080 6e08eb56a24c164ba56b2c6d6870a8babc3a70b48120b53c10bd6933de68585d",
        "constructed 1140 fcfaad15c355fb691c63ec7cc267fd740fc9b8dc26c016e80339f576223b911d",
        "constructed 1200 87921d1c3d02e0707179393a0d66ddf19a074db329fbc7daea261f2d7107d41e",
        "constructed 1260 bda4b10d8497bfde82ea910b881136ad478c78893cbdbf8a8f46b172dce07f21",
        "constructed 1320 fba4e9cd2da2fb22af260921f04eb5104be03f68fb012c3fa8c436c46b309cd2",
        "constructed 1380 757a11a4d3969ff5d6021ba40fd5cf4aa5e5fec05c8e2e5bcacb8b2d21c79a46",
        "constructed 1440 79dae156a153d1855123d256a97605ef722099736c2ace62ad7fe031de36a280",
        "constructed 1500 48598c0ab535c80a9e0587df5c08aca20fe09b39a20d9058b2bb900f14b25ea0",
        "constructed 1560 02c77dcbe9fa638654285d8957da42bf95f4914f2b34d1fc175d22be5f528c38",
        "constructed 1620 339bf727dbdedc9382c80d2ffd03a41c6ad16087323a274f41011bd8383d1455",
        "constructed 1680 b37b33e5e71e8e1dea7d25fd769debf1557503d51eaf296418646530f88abe45",
        "constructed 1740 34ff6ab85a3c249d501fdd3030fd71ecf808b8c55571ee9aa769f2c5009b34e5",
        "constructed 1800 1b7f317e619b864ac74c8c009b8eadd83f48276d9a59060d08c7820921307354",
        "constructed 1860 b752d814a2ae96cc8054798a83cc6fdd773f9d6f645eac341fe7f311eb48414d",
        "constructed 1920 677ccfc8f0c7992ce3434a301d8dd8d6f672dbd1647bf9871f8ae9dc23c066b6",
        "constructed 1980 874fe379b06e1e1b780f51f10af774867f816325d2781c91cb64b77e29a0c748",
        "constructed 2040 09d3dfda14efbbe5ad144da4d1528ba4335bbcd6e41af26aeb398d1ca0b8a875",
        "constructed 2100 0af39338edf1a43a058582844b9c085bf94a38a85549c7e3cb312ecea2938b02",
        "constructed 2160 234bfe036f0d10a46e1dc4683cf17c46e20671dc926642c3d4288d31c195eddc",
        "constructed 2220 478bdc62564b19c046d871885fe9665785ebbe03acb578347e463f89d36956f9",
        "constructed 2280 0b3e97efdd16dffc101b8d7d853e63defdc12f8d4149a6580163c553595e2b39",
        "constructed 2340 fdd56d85cb7e1b34ed646a20e58493c2e79b46f06d2e96e09236aa56da5ff7ff",
        "constructed 2400 aa48524213fcefa40048f7607066d93aa2969bcc85058d639b07295c9f2fc9c5",
        "constructed 2460 7bd725b070d6828cad0d0937f73300f3953a02d5ce0c1e4ae61a3084dfddc11b",
        "constructed 2520 655ade65f25b6aed7129949a70ceb05ecf2af3099443c746112536025637fae8",
        "constructed 2580 ea365bda60ea773bc9795cd520d4abdce60d9568d35d034d28ece90502d46f15",
        "constructed 2640 27f76cec4546c35d0dd2906e317edac6800b948576fdfeec6dc978aa1663d456",
        "constructed 2700 4384f046511e50585adf565b6f0a37eba56b005138d1bf736ac3a306c958a0b7",
        "constructed 2760 78e52e5ac0b77b9f55b1504cbe8d6842ceb40d516d1d2325b6309d355ac5ded0",
        "constructed 2820 ad27c10b3c0237cf4c9a51a40931b9278f542e95ee90c59f50378595d53913e3",
        "constructed 2880 52151c9fe035cdd1c748b5b5786ca8830a70afa11616594ca74bd898935e9feb",
        "constructed 2940 b08516e07e089cdd6d8951631e81efa8e5e54725918360f4e868b28f666e7c4f",
        "constructed 3000 f0e80693994f91757ab2f8ab4680b51fc94b9a47d1f654a292ae338fa79b3f5d",
        "constructed 3060 ac3bf3d708effd3176226de498e39cd9c52acdafaeb1776b86e9a3c991cc5dc0",
        "constructed 3120 8b3468e3b58a496c8aa72f51d7a2c31730c80d341fdd4bb1ec775a7b91926def",
        "constructed 3180 dbeaed81d72723e11c63d36a1d63571df9dff7995610808e23abe6f6aacf36d9",
        "constructed 3240 d054069062c75745517306c613588ecf0fb750385ed4357f4b195df28968ec22",
        "constructed 3300 23bd038f71a7c40a56a02ae9b6c2252e759a662f612b5f512a3d05efdbf54339",
        "constructed 3360 f5fc0a52a1cd83d78ffb10ab2765222c6829f41e016085f8090610f364ac23be",
        "constructed 3420 282b4a9625f13db655ab2703498b91c5359dc612fb81cc67317781c4402ccf44",
        "constructed 3480 e7f0f78c5e8c91d5064552fecdd9bf1b037b5c48a5384dd80d02606d19450d33",
        "constructed 3540 2036461c1d71b59ec46958b2c3b4109b9db0eef3e6737542599e7b0c3cd8a310",
        "constructed 3600 11031656469758bf80e88982bedca2d465c5167b04ce5117c53bb58ffea596bf",
        "constructed 3631 d68c684954e76ef452563f43175b3ce30bc0bd3664a39f4c2ae3a4f45bcb20fe",
        "constructed 3660 51e7a3b6a8432eb329aba6208728754449f70721cc84a62af9cfc757f55042ba",
        "site 13251 e9dede224476a0b3aeec386628d6ee1e5e119f3389506fd926910a5abc5adf16",
        "site 13260 7a006fc98f4ee9a8b7fe567b07e31db5c19c71b3180dc29d339c9bcf0a5ac1a1",
        "site 13287 07d25f2a01c8c523a97e8fccb725bef39d1a7786601e0a3cbf0cb125c64fc6bd",
        "site 13299 78fcbe73550470359730f26b84eb8a26bd194c5d5ce63895c08fdd46ec480c98",
        "site 13312 2f614057545fd7b4b41661ced7da77933a46b1bd6c5fad7e49529535214abc54",
        "site 13320 f699e937154e916601b1534792ca78f85fbb0418c46ff42f2e96abc007e5f440",
        "site 13331 94f279602cb88b712e014f1870d35509d93ab9798f33d105cc2937047209dbee",
        "site 13356 07df2620b5f4ece7b17a39e41cff1674de2a6695d03986b1e05c61acbb15ef05",
        "site 13380 49a060f698423661d489c349475047d72f8f97eb90782b10cbffe156b9229b1f",
        "site 13401 fbd2acd9cba68d5a743a3ae6fef6c2359df5ce2f350bb56bc81127d14424da3d",
        "site 13410 28652182a8f17f7421f5eaf472320bc677e4e6ec4eda8ac4a25a9bcc31a45c85",
        "site 13415 7024cb38e039f6d3a45e99fd277470b420a651cff3b4965abc089fbfda635d58",
        "site 13440 fa3f3511dadbd5521015ba3e2b4f92adedcc845b03c5ee4652806c73381b8762",
        "site 13460 00f3159b7e1a4bef30915685df7dfd92cf0f5e2a72803a8535155b87040c7b8b",
        "site 13477 dc92d5671f001620259846ec514b27ab701fd94b0c13584485af99eedf50dcbc",
        "site 13482 dd9731cc4c9f8878c4f2d45e6e903b7a6a0850a1c7585f4d67032be058e48132",
        "site 13495 6a2c438896d975958b521afd9a1c0fcd41ef766648b44fd3574ee8968f18ce97",
        "site 13500 b280e0f0f36b2331fa48169c9bfbe7c6d3eedb3762b0231c4c7cea1a2f4e6f73",
        "site 13504 d470d0e8d945d34201dca9f80c636290f3fcb3a4b8f98757c50041e28891d4a5",
        "site 13548 25355ea3fe8ffa9b821f512c7e2895ecfbb0b43852f134311f388d5d071c189d",
        "site 13560 c967457f8c2584357c5f59c97c8e22b410526e52733d85e076baf9bd57dd1055",
        "site 13582 ccd67ab287d6346920b409d8a716ee94239d21c88cb56265d37eee43c39a848a",
        "site 13583 cdbfddf70a3b48a9438c5971bf4563cb55f69b9420f008fdc164731070639f05",
        "site 13614 427fe1ba8131a1f5edb539d47dd090594dd2b70df3b7a178ee471a9db16ad282",
        "site 13620 b60c9504818ea3481d886b4e74a652152aae994d3c480af6aff2c631535c4039",
        "site 13649 ba318770c89d1d9e0e93fc42d322ffeb9b66ed76cfe44ccf4b6925f32eb342ec",
        "site 13665 8d734a0570965c44dbd43a9a0ce180dd0bc8cd2af350e9ed9712c18b60abe38e",
        "site 13678 e353fc0263f3403ca6a5611ff3943d1282af10cbf4bb04952758fa0b18b99ab0",
        "site 13680 b6f638462cbb377ee9e63b1a4ae318b9679de95fa4be097144c880d1ce0c10d7",
        "site 13699 e347b69edb188f83878b3dbbb19808eb9be89d143f11f81822a24cc21262c59f",
        "site 13723 1e4de4106a91aceb30f8932d24b4d73b7c8501c73bcece93b7e9f7f648ab2ba7",
        "site 13740 a4a1b34626066b30098f24afd5775c2c4a4045da05d4f9ec17b90e8694c29801",
        "site 13744 8d8e7ed8a25901f2c6de312b2f230a1179287782e99118e7e14ec79e506633d2",
        "site 13756 04c7019fa2f32efaf8d59fe30b869dc2aad239f6314a9f5ec6d83dbcfc1f6743",
        "site 13800 db5ae90c1afad50c5390eecf48d952570c8cc5b17dbae48956e8c1e561e1b40e",
        "site 13804 7fadb38e76d2587351ca7823f014e528c5dd1d13a587aeae54771d1484c42de0",
        "site 13807 05bc6d0cd62dea07ad572844b1cc25b950ef9b5a9114e27c60b56e014f8e850f",
        "site 13855 0a3dd3cf3b5862d3c8b1c8f1a680044a5982645c02044b72a5aeec8ca0247815",
        "site 13857 0e4c753f0662cf5c6591638ad44481981e140a89bdd2d2800eb10b4418666375",
        "site 13860 edf4825027fa8e4768ab22472e90106eab7649e4471b0c615c229b557a88c921",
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
