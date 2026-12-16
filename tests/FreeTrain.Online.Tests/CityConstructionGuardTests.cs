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
        "constructed 480 9985cf58304955addbcba725d06de96821ab51aad25bdb086e09e47262dc89a7",
        "fixed-complete 2302 5c8ab1fa44b2056fea2a31b85588e9acd8e6b328141c0ac361c05a3c0996331b",
        "variable-complete 3631 06754a0986e40a8fd5c79f7856dac0eda5ab178d3798981268bc222a77471ecc",
        "rotation 8640 a879ffa2b26b988837d025138a6ca96e7d98cb9d5c2946e4bdf8d445deed069e",
        "site 13200 05e7889d72f4163f2449d86be5aea5d3670b253306aec86414d83f50421060c8",
        "completed 13857 4bb81c476bb1589919d11c1f6b95a86b51fcbde01ff845b7360bde458c9a3cb9",
        "horizon 14640 b1589352f7a3931152688944f0ca839e070f7175662cb926b2861184fee6f938",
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
        "constructed 527 37e9f0863ffe672b16b9e2e40d090b77a962c7fd75b2b06d4410eadd260a1e79",
        "constructed 540 60cfceac6e8f2d3f93e7c118fdd51fa7d3189a8c495820df37cbdfb3df16c0fd",
        "constructed 561 a6338f892ad48b21de8329d0f5a00c061144c85caef4edf95fe7304a438b4ff4",
        "constructed 566 0995bfdf0d560426ea18dd086c3dc02ca63d3c3592abd10b0adcb03e067dfeb2",
        "constructed 594 907ae1529647e373acf18d86ed34149a446eec01fb7ca4632f3ea1abc3f73d49",
        "constructed 600 8b992aef177ce7e65b999d4bbd2c8974ad6b4370fd2c72d336746fe8bb04efee",
        "constructed 660 212d41552ed0f052acd6531b6b3cb4addfd21712d30f5633f2fd03cc0681132c",
        "constructed 720 281639a6eef49f0566590d9b9219943b66d64d22f028997ca3dd45f98f174229",
        "constructed 780 419377a2cdc40be248a59e2c1474dd0d13c76d0036404ca16071d1a45c919f5c",
        "constructed 840 5e93ccaf7b198c5ad0229d59a9bac2efa38cb74eb4fa896bfa2e0b5292b539dc",
        "constructed 900 1144548e9927e28cb3ac58b01b1230b62480d8a9a5ad187be58702b737839fc4",
        "constructed 960 f48a120c8ea883c70aec9bba983c0c852e78e9702ab74d6ba2392baaa3d89342",
        "constructed 1020 a0022c2d16710c1acc3b8813791d4335ddcfd2b9c6d02124683c8be0d19fb72b",
        "constructed 1080 b5bfac43ee253186082e7747b90a91a5cb468f13797d174c4df74767b04361dc",
        "constructed 1140 5756e206a1768f57f24b9ed3a0ec7fb948fdb48f0a9049c02e12ba26dde7e11e",
        "constructed 1200 343a04b3cf767a1fe016e9609e3ba898ed606aaf00b345ec8608d6412a0236bd",
        "constructed 1260 9ab137aee98cb725eb4916408350d7b3d50e351598467a411f40e7443c214639",
        "constructed 1320 c1c7f0218395bfe74dc8213b05b1b7a835f263869221247595f46db516096f9d",
        "constructed 1380 3c77461dfdc2e01f69424ac29ee8911d2d95ca80212dc8bca6f2179c7f985193",
        "constructed 1440 4cda190319649b262046eff5a33daa7fdc8403125ba5f38b9b93e5bfec69e86e",
        "constructed 1500 2b180e5ed249ba2ded47e36169ae6f9cc818da37f03be0f9af8f2112557463c0",
        "constructed 1560 6bd3441e62e87ef4bf1376a0816b6526caf6e843904778237f67c4b7d2db9b94",
        "constructed 1620 158519e0bc9d8ccdc8de601303ec80ae65faf8c384a1244cc4f297c497527362",
        "constructed 1680 7b573c20d937418f47eba00aa8a6d50c3bc51222a159fe9691848b0384156856",
        "constructed 1740 1ca4425e7346cc857711e04ce18741780cc6a14e888285c7b434a2794379ef78",
        "constructed 1800 e2cf4ace65a258a4cf9976cb309537f77c44c2c3e5825fccb18463baeb1fe008",
        "constructed 1860 2eb2e7e40701c333be8fd05a282664ba78b55576b75fc50cf92c8d092b0604c5",
        "constructed 1920 89503fb49be6b1e4c98c669a52cd1f50350ddeb34895f3223e0fb40e495770a1",
        "constructed 1980 a3cba99d03c7fd6d10c8b384a5362615fb4abedd4e4ecc2c5aa719925bd4be19",
        "constructed 2040 e6b6e5256023cfe5d16cf703f6fd75a9fe2c5bba57262754e0f3c1323f778020",
        "constructed 2100 2357deabecca05c40b113873f2bcc6291c4121d9e3e59ad0eee21e0acd0246eb",
        "constructed 2160 891ab8773436b6cb6500efc8e32319c6824f520c5f5aac4ef0ca3a91b25b7b2f",
        "constructed 2220 9dba757ad5865362da2a34d941d9a19d4684c6a4d362c51a8a7276aa49619563",
        "constructed 2280 a2eba3cd79d71c40f82a2503571a4dfa0b7fdd5e253ead4bef9c28132c55d139",
        "constructed 2340 304d2a46480043765f3c3378525085b85d77435025251a4c8ddade2ae52332c0",
        "constructed 2400 971a24d2bce02a473a282e88a2ea82bda9ddcae9a6a7c3cdf0c9cbf5b5ffaf1c",
        "constructed 2460 0880339f6ddd3d3e6a5b61a524ca74ec1148e7bc08cc69ac2eba5dd33cd952e2",
        "constructed 2520 9eb3fb42b950d25aee2ccd29306ec3c695943c2c48d542dfb3d62f724a450f8b",
        "constructed 2580 fcbfbefb70bddae0b88d932b6f418868b828afde444a2405d7880286f51b730d",
        "constructed 2640 7c12996033abe878687727fd7de599200afa4a2fdb1509e66d9e7397e718d4b7",
        "constructed 2700 99d1c5182709932212cca8d1e08fcc25e1c14d094637a01a500cfea5c78e8202",
        "constructed 2760 883e4ce9cc593e6301b12a3f4e877a62ac6b859452af26423be7f809049dd32c",
        "constructed 2820 bd201bdc4b5bb7b065dd15f096649ff5b1ba61d29943fdc6b67e8b335f655edd",
        "constructed 2880 81476993b1fb9228fb912cffefe02fcfa8c5eadea2a71ff8696eb901ea1efcec",
        "constructed 2940 09c10fe0a1db0f46f2bd1f1bc377933a337bc3425f83d909436a4b92801b0ac6",
        "constructed 3000 e81f0caf86d122bb4e96d9bb126890c107011f7d8a00b5566c45037046fd4df9",
        "constructed 3060 ce8ebb8408390773d585bb95b888fdbeb8eb32831d8c892bb7d6c6ccff746b7f",
        "constructed 3120 e0dec1763068ed5b9c0aca93c1c9013097108f5b8d150f0a79fe5c6c62f6a57b",
        "constructed 3180 4f993bd6213ec7bf900503b08e82e2ee0b80d6750dd7c86a55b2a5f8ee8f3580",
        "constructed 3240 3f8263f58be3540e736d14e6ccdacca7283c1f3ac1d051444567dba82e9f5b11",
        "constructed 3300 6bb88b74271923f45994b48ece0ef05a37357d7d0af131f8ea3c95975f30d26b",
        "constructed 3360 5b78c88a0df57319ce60b9892e2aa48b89884f404edeb55f1601b8220cabdb20",
        "constructed 3420 1137dde19ba9ee2b5ff219ff1dea6821887788f22ef57ae544253ce1d788ec1d",
        "constructed 3480 19dcb8d2ac962751b5b60d6950a2ea3006a6a4d4b6b879e43749b7e981abc2a9",
        "constructed 3540 e465648cace6621b91829bee7b108bf1be55c27acf142038f803b04172604de0",
        "constructed 3600 1c85c6f2c014404e92290b591dc43cd315c02bf610a491ffbcf537f08340fd20",
        "constructed 3631 06754a0986e40a8fd5c79f7856dac0eda5ab178d3798981268bc222a77471ecc",
        "constructed 3660 8c53cdb769b3b02739b69468269d981cd4c9b069bf8547363c2a61134f35e1d3",
        "site 13251 530016b137887b80d87471611711b06addd663a285de68d64733a9d718526382",
        "site 13260 fcfccaa1ff3a715ea9e8078750f65e0ec974dce3ec0a69499ef5323365728fe4",
        "site 13287 153ea2565a5e05139b222287280585bc38dbd3d84858245b4f9d3f9c520da4a2",
        "site 13299 5fb98cda62285c025e69971472e06e33db2bba8b9b1ee1467b5aa07d4ec76ccb",
        "site 13312 6ee2a05783788aa8d058573607cd65feaba85ce2958ff09079811807a7230700",
        "site 13320 99c866036bcee515657b49dc23c784a40ba525dbe902db4b3c425b59652537fa",
        "site 13331 5c2baafb27426bf14a8be848fa783091fc4bf69cacb9ecb18bf1886868f54a6c",
        "site 13356 dbe3ee1474edf8e2e98c39afad204cb8ee260abdf9b0de667e7867f4315e4289",
        "site 13380 418588151940b42244d7a906bb0253f6c20767d5ec8fa9d3f71723f2017f8c2a",
        "site 13401 67289535be137a577428d15930687b72e030451fb8f98a3e92b7369ad1a0a867",
        "site 13410 14e6e535b3bfdc01df7705ac524a88eace64a0dd02b8814fa786e47b922461eb",
        "site 13415 667fa96116cb8133fe391c2191b17701a1ff9283ff7580475a51c701e3156b29",
        "site 13440 8db05a1e18141900dba1765af3747af1afdcc5f8090571309b683f154f2e04f4",
        "site 13460 5df9c8cdf3842ed44124d5ad764e6b0ad80381a6366fe4bde448d266a4c72e6f",
        "site 13477 88e2da8019b6bbb02218d369cc91915233e00e702f9ab36c31566ee4bd4890a6",
        "site 13482 07f2212f790645d5a901991ad26f1a92ce965634f7513bcf4702b2a25dbcf6da",
        "site 13495 0815e33ae10e4a0c76c597c24fa92c93f6446498ac862faa14eefda6cff6252d",
        "site 13500 b008e44325b35b9052199f8999e4a4fce1810e58a0ca08288a5d89feb8e3e9dd",
        "site 13504 14e4755f55143c117b9a4f5f7db563669ca2e3f68a1dea7cf2f4cfbe1cb5628c",
        "site 13548 0e875766ff08b7a2bac376dc069588b08df8724baf4db3d86b74c2e0141fe55e",
        "site 13560 a647e9007dba5b71d242a7d40e25897d4af5172e5e8e151700002fe27e62892d",
        "site 13582 7efbb777fa1ee3cbfa81e0ab4f90c362981c0b2b6c7236085b502e91e79e1972",
        "site 13583 97b4bcc79044829cb0c3047d0a85cb853038bcb730cb74fa8e5449484e75b661",
        "site 13614 89bdb9c7ee8704423178e506582d031b1a44eb7566ae21fefbd749b03ba4f0b8",
        "site 13620 051b8671d4cf6f6ebc9a408423659bfd0748f301b51525056961a033175d39b9",
        "site 13649 5542d473678a322c731612f482631e17e04b865f1ad52053e12c5449f4e9948c",
        "site 13665 4f998e9636fcaf8bd5485c51e4a7a5d3404b0bc4279aefac53b4fe4607ea13f1",
        "site 13678 675a5f174b2a79398d88c6b0c7df17a80728d537a5ce4e3dfbfd7a2548deeec2",
        "site 13680 c19ecb17938d2c8ea526da76ff8389f3acfb417a5117a62206a9783093d77019",
        "site 13699 9e3a3d3be61bed38660d80e3d648baae457f682ca847ec9b12f7c2e4ad589f9e",
        "site 13723 443bae8d2dcef3815947d64112942614d8dc17e26293cd31f5a2648ba46b0f64",
        "site 13740 512a0c6f75bd3e8e0345a161a537d270babaeeab97dbd7e89a1da2c46d5ddf0a",
        "site 13744 d5f06f5b34165a1510f196a40478fbfe05a409447e90736b2f2d9612d6aa5cef",
        "site 13756 512b3af1a69d82a60948338f7f381b3e084a200463569a843efa81f70cd80e60",
        "site 13800 56ebd3ca05fd048d800471fe2ea599f4b6f15c0cf959931a36af67da5a661b16",
        "site 13804 fb50a416cd91a44f5c0889b1c5e310d0997ecd4196b5a77df0124e3fda88cc55",
        "site 13807 f23761b9d9a94e437e566171b9c79afeb77ebacd46d2e30ce22489dd65a74cbf",
        "site 13855 2fc515d1cc41aa3643a53130ffc603bf9e673ee1a5d2e1fec358dbf98f270f83",
        "site 13857 4bb81c476bb1589919d11c1f6b95a86b51fcbde01ff845b7360bde458c9a3cb9",
        "site 13860 17b057a002b3c8e9a3b1c949a0c2f527387b72b9e0f78e61c8ca83addb848028",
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
