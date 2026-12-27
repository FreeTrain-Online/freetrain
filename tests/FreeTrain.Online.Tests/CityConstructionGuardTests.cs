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
// The map-edge exit rule (TerrainWorld.IsTrainBorder, 27 December 2026) re-pinned
// every hash and moved the development site's minutes: the scenario's tracks now end
// at the actual map edge. MixedCityScenarioTests' independent model predicts the run.
public class CityConstructionGuardTests(ITestOutputHelper output)
{
    static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    // P7-29 seeded trace milestones (catalog fixed/variable completions,
    // the development site and its completion, rotation and horizon).
    static readonly string[] Milestones =
    [
        "constructed 480 e1df926feaaec8c5584ed8d48cbadfacdd4163a0ed5119f871242fa1a4bf5651",
        "fixed-complete 2302 62fd26c50e50d0e306bf6d822628b299f4774853d6331c83afaf69bd15dad449",
        "variable-complete 3631 e97e5e9dbc11e73fd6aa683a72c14ac5a9e3082c3706face3faa7ece85c858ab",
        "rotation 8640 e007a39b818aab1b05c9fecc08194e0b85a2b7d3fa1fc5b6e683a0d81191ec4b",
        "site 14640 84db16818cd5e8724a0efaaed54f7232cd93c65b65859b54db6fa7b256dac237",
        "completed 16532 eaa4a85b02de93756f22324dca8c995df5a45b0dac3675c98aadbe9d74764fac",
        "horizon 17280 758aff1e81ecd4b2eb99bf4583a96216046dab32bf51d9ec448200aa5dce6387",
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
        "constructed 527 c101ba5747a0306b5e4832a16c5a589b104e3e61fb4e8eb5ca1e0a9f438ace95",
        "constructed 540 3a6ce4687bebdce9ce4bcca79c298a9ec56c100cccf748e384e93eb005955c2e",
        "constructed 561 252aff0367dcf08a3bdc8d02a26cd57be6ba255fbcc681a5eadb47043fd22b11",
        "constructed 566 d0ec12cecd80511b350221f1a5a0fb199045a305c47f5e7aeab82f1e19687d6f",
        "constructed 594 63588e7c052e3b866d31a11c41e6edd9a1843971593908da1667251d67ff4642",
        "constructed 600 d20ede187fd543ecfc5aa385c7f0a3974e6501c50a1a919cfe3e37c72dc841b2",
        "constructed 660 672a4f4ba667d48182886a59cec306419cc6191d9e15a2c6fcab90e16f709f35",
        "constructed 720 2fce1f3629bf04752e8cc3c8a767710665dfa714aa4ba958f1850d6d865bb87b",
        "constructed 780 c5d0baab1752350f831a91992a69b29d9f087e18f666e3f2a8f60b23405964c8",
        "constructed 840 10bec9bdec83dd57b331b0fe98b4b9a90ebb70e1cdc09a9dd6ca6dfa183db3fb",
        "constructed 900 608c10167d712f8663a66d32f5d80615d364a99efc16935a53ef927f74626b97",
        "constructed 960 5f1d205ec1e4ae1b58b571f3b695f7cd4e2ccd54b86b6e9465b36d8a3f948f26",
        "constructed 1020 5645efe0be7a0995b076f32231a7d11311a9210f3dde702137a3600bf572afb4",
        "constructed 1080 543bda29a6894703b5e118ac1da82ffbfbdb722ee992420e219ce0d02ec136b9",
        "constructed 1140 1a078b15d236da3b78e22dff242860ec25ba8d0f966b7014dff18a5c6aeb52f2",
        "constructed 1200 b30dcd112134fc4df17cb0cb6c2792ec9cb9d376ad2a5a4df4536263324c5eaa",
        "constructed 1260 5b71fd402c1b4a8f2220daa0617d4b349d4b56f537d7f55ce994f82149cf433c",
        "constructed 1320 a029674e85b79fea63a5de56335fd5766d46f419e5700d1c6e4d215f2d289383",
        "constructed 1380 ea93d3eb98b2483e6026fd3540a53569b464028dd2fce411aaf748e1b18d93aa",
        "constructed 1440 47e5d734b4be63db9e5912474eb9bb5d28bc6584e148dcf595ffdbe47784da15",
        "constructed 1500 2bd9049bd79a5f502de203d2ebfd4d1be74061c3b0e4aae2fb440d1a201842d6",
        "constructed 1560 cb5436a1aeb9699912705f677c60a0876cdd7158d4c649e23492a8ed45c7d844",
        "constructed 1620 573ca4ba4990271b6d7873cfabcf18bcd8183cf22714bf84eb1e687eefc3d95d",
        "constructed 1680 7da8ce0b7e63f065d66f86dd5f46e3b7ecec973fc0bd1a2a7e3af731194f321b",
        "constructed 1740 4a77c2b2d26cabc9637eb6be54585277219e6a1da86f26be4dd987caabe65305",
        "constructed 1800 fdaa2a8c5119cd60fef63e490e156050d365ad2f45053966c0b791f86aa89177",
        "constructed 1860 2b49e64f87d5bee08529b6a2b378acba0dd7c9764046c86bdf5ccb2a4f3e1bfc",
        "constructed 1920 36d1dc70d38639b22a71a9002b2eb122e687103776c3af240ba8ee3d7c24a025",
        "constructed 1980 e995459a40895c7aff477e5ecd83a2f472a4dbab7abf3ce9795defa9cb8b5e15",
        "constructed 2040 a8f7366c03da4e7446b26711d030e3c63bb7e00fe4df2f214219a1e24c5d2ec2",
        "constructed 2100 2b0ed19e2a61cee71fb677fd8210e1cffad23e033b11d2f59deb97398e7c8639",
        "constructed 2160 84ae8dd743d237a46b4ee65c7ec5d6dd324b3125f7b03c40f354406bfb42961e",
        "constructed 2220 d0bb5df1f7f8f92b0c5149bb136a636f916a15b2a5ecb1ab36f71443338e962a",
        "constructed 2280 f74c129e8349e468c0781572fd27ce27af15b0f251213286ae14be0dbee6494b",
        "constructed 2340 79556766591a8c5a3163c5f311eedbebcce3a7b9233f68ceff03a148df0868e5",
        "constructed 2400 97eff13310cb55fae858a7a51b9e3e9621ef0de710fb23ed6301512e2862dad6",
        "constructed 2460 8e34b284da66e4101960ca34831138ed0e0d7bdfc1883aea423f6bcc739cd385",
        "constructed 2520 168778647cc93b43cef4618e8a011f5bcf73d4a022b74b8b11493f495b1dabdd",
        "constructed 2580 76028b0efaa2d4224af869174696d054806d3ffdeb304c60694eef18ab414aab",
        "constructed 2640 57fc13a6cd4a17df2f8ba5de84f3d44b3e9c7f6a7c307725a44e06a9d4d12877",
        "constructed 2700 0fa6b5ca9bd9e1741b90cd169d4091b4f40b57b1dade7dc4a3a61aa2f9d82efe",
        "constructed 2760 30e9158489692015f97a79ce37173617a37601bab9cb542767870f94303fbda9",
        "constructed 2820 ad17e102faa388db8c06775ba13791faf907119e99361aadb94a58da95ef2bf6",
        "constructed 2880 dd536dd436cac7e01c4fd9b0d67bf47815eedb4318dc8a2d6a6f766eb7377123",
        "constructed 2940 840209e4223575aef45f3b9083c1f0b45e7f2c5a594b77f886cda7a302983740",
        "constructed 3000 700bc07399023235cc53a2b7b313536ebcec145610f8d6f4d4768069d6597a97",
        "constructed 3060 747c6973f748b4545794e8959f79f171261f42b065ecf75a2ee75ff7b63f5a5a",
        "constructed 3120 37a9c593a12ee06e9468c97d4c94933cc4bc782e938d4b1cb36a1639bfa7e0b0",
        "constructed 3180 eb1769d306832505249dfa94aa351bb8d20b0de66586fe0339d886db76132a30",
        "constructed 3240 7d934743d6744c7b7acdbe9ad5b9f6310b77e6f9bfacfe39e78ee8a8e0b7fe31",
        "constructed 3300 3ebbbb790537a015c0bddd5e8147c533fe12b00668d60d14b95b08db736fc8b0",
        "constructed 3360 52d6f65291dc23b3f9200764ba4253df16be14a0e98c9945c627d36a71c71863",
        "constructed 3420 ced3147e01cb1538cc4328abd15dbbbb3901da814297a243cdef26ea0778eaa2",
        "constructed 3480 54aa5871b141f36d7a8caa17bc7128560832419c191d196aceb03cca60162fe5",
        "constructed 3540 da4aa320a93ffaad22561d53d432cb9761d77a765f8ecbf475038195926a022c",
        "constructed 3600 42b3dbda5513f81310ff0200da699e8de25e7d0c7053e11e32cba36ff42edce1",
        "constructed 3631 e97e5e9dbc11e73fd6aa683a72c14ac5a9e3082c3706face3faa7ece85c858ab",
        "constructed 3660 196b761372aa9db100b0ce189d72d2808c9262a371694e1f87a82929678ecf4f",
        "site 14700 f090c8112d6f55a22880e325da88cd533cca87a3ada04563433951e705d3917f",
        "site 14707 5470de2ae7823bc73f1183bcaa0e436e90fcee3146c183995f383f71505b5f10",
        "site 14724 2bc843a891219c6a278eeabaf9602198c0d51c773af3eaeeb1450de70b6c2942",
        "site 14737 fc055829207851a5eb2157cdb7533a5eddb186f62385419917f7eb8b1e2339de",
        "site 14752 673aed763b91fab5013dca1231c8eadbfcbb39bacbbad5181b276074c1481cc8",
        "site 14760 2f6dc94d507e3ae9ee8ac7e1bde2bb80c13631d41a1c305d52092f3f24608cae",
        "site 14794 9926b92a025420b3b611ae03232960975a6cc0f333e5b83a38d6c281754f6068",
        "site 14804 7217a3b42ad85d38751e27888e74e2affb05e4eff8c7750bc3a424d3413c02d0",
        "site 14820 374ad1716d6ed07f15bc7fa7622eac7ae482fba11af456c36a4281217b6b24ea",
        "site 14838 ee47034306ce7b4698f020b8f1fe0b662f51f85cec5bb9c828a3fc9f6201bff4",
        "site 14851 f762118f465c3e8fefa743fcffa2b94997a1001ad9f2cc0584fb3136ebb44f2b",
        "site 14868 cb76fb7e147278b0407440f8f10031a47aae999adf38ac68ac48457689534e70",
        "site 14880 409862fb33f75a691b41fc2544b4d25f11c7321a1067da1a2c0363684a2e6526",
        "site 14883 5f7dd51f5b56a0a2fb92f4337d1ccd0d51695f3d4db4e8a4730a7ee4342777ce",
        "site 14935 95c08f9d716076d176f72dab3e66df86f34051e406b524326a9540cc71ca194e",
        "site 14940 e69819e2b2939e5bffa7082691dbd47ff5566351d48017cd702fea3eae1097a9",
        "site 14942 cd3795ac802b1075a074152c0aa7f97d6d1dbc58e8b88177e7fdb1ff12549ca9",
        "site 14945 b93864be6f84b1e4bf58dc6bd87b05cfb470bf4fe36a7d3b1f1d546b5eea971e",
        "site 14950 8ffc3c9d2e1d8760f7085e87fbfb04e844ec4ff7729430194dc50ba5312a81b8",
        "site 14979 9d322375a2ac584b443f00e122888185d64fe80b9563d99da7dcc2aa731b5cb8",
        "site 15000 935d2597e5ff78c3c94efdc8feedb134417703fe5c268ac613bd330dae11a743",
        "site 15008 d7443f5eefb3daab3236ff2ef943adb7a52fe181b98ae84d5a74e6f7b9eb5f45",
        "site 15040 bc717e025548bb3a539ac3fba3f722b8a16b343dd76144702d9f4548298f8605",
        "site 15045 bec83e2d3efd6533be2cfb6d4341cb01b265fa57c9c536629692be5104cd8c98",
        "site 15060 1db83b84e5e4c449e92b9fbcb8da6b15262c1360073fef3c0277f9920a5ae856",
        "site 15064 d9c0795c6d3e521a99ddaa005d810af65bf9eade392ed99c707489e5b55b861d",
        "site 15091 d752e6b61720c0a876af77c8cc3cf84478da5f8afb14a9f21eacfbb42aea7459",
        "site 15118 a6563e18d093d49440f131ac88eff3fc7bdf4e9de7d50d257514dcb8d9bcf557",
        "site 15120 bc7cd8513757bba6feadd78b76fdbc5e077e09224a3520117659aebe8b1a7b39",
        "site 15128 596c6091ffeb07d8c4093f8e7f66b16dc406e6191d845db50d54666717a3e720",
        "site 15133 a14448ac0400a08214a1e9fc1942db9304f46262e37823e05f5b7526f39832df",
        "site 15165 81b54c5037e028e0510fa53d3b7fd26d445232650fc6df29bec2f5fef9859565",
        "site 15180 214d8e9bb761408a033de6c9a24a88ca5ccee44f77710cec1b1267c6f53f404d",
        "site 15194 3cb330735ce18d5b5765beeb39a22c9db3d6564e94898f13af48c0a3f4918c75",
        "site 15209 7cb1f05fbe7d558cdb98eabdef5c888479cc5373090b0e6ebf7f5690dff47405",
        "site 15238 1f8d3a3a615f315677fe7b2d4795dfd8bdb717c8c5034f737fe1372b895737d1",
        "site 15240 5618d2cb785af3c848b8c8cb28bcb1c710166ce30aaaf07cae8416eda7ee9376",
        "site 15247 e362d8295218fdb5caeb7afc165235ab5139b0559a75df3a415c867524bb4537",
        "site 15249 7496f9a14584815f03e88420e112b643571e9f97cc49322ac083b24c08126e9a",
        "site 15295 31bfe528bed2e64bca303cf64c922c50aa71070af0ff5812c0dac86621fe8a56",
        "site 15300 7af518695b0f36b299f731a19f18e565e20e0cf7de1be4fee07e2d6186237a62",
        "site 15317 580070a821729bd90c8eedfc30444d065a8e2d40bf88927ae2972c3a228ecdf7",
        "site 15345 84490ac7f00336dde87d4d41f8f33ccba337c879e6978e465d5454412b956827",
        "site 15351 85cb41e237c795c4683dce39a91361b849d72fd21290d02268176dec69b23949",
        "site 15358 a6ee25cc213d6c4a6697e8be75671bb01465a0707ec1049dceb3facbff988606",
        "site 15360 f373bec0ffffee19df8bee44df0189d3c81a88387530a8dcf9c2c6accca590b6",
        "site 15400 84050797a255372bee9df519d9415fe6a29ceb838bbd138851cf5b93e1e876dd",
        "site 15414 5982445b9290905051af1e4eceb48df05b84f47eed8fda0960397e9f528bcc0f",
        "site 15420 59b30212a3f5411fffb3cd8c62bb4ef9fac1c04de0b2829280a88e07b67e2d5d",
        "site 15457 438913f4e54532937e429eae7e30fb5046af46cadcd0e8b07287441fbba5e3ae",
        "site 15458 2ccde12a564a8ae60ab8e2e8da84259ff535219a1172ae32476283a7d334e9d8",
        "site 15474 1f588fe83007b7b1882213b4a8dbacf2dbdbcb58f29532812ae6e629ec70378f",
        "site 15480 76f5f2878e86b868d20b0b885c8e001bb99e9c344f44995f4ab3a1fd62650560",
        "site 15497 22bc0f4bbed1d04b877a03cce5995355334136cb5b0facd89289613600e4fc82",
        "site 15534 7d8655e6d5683eaaaf5b21fe8ce4ee31867b3321f043265542a29fd6359ea3c7",
        "site 15535 4ef453bbb83957fcbabe9e21bb2de2220b2ddb29808be5f85b1b9ca665019226",
        "site 15540 4a6c5bb41607f528e675e729706ccd09b5ca342902c519f6b78fefebefad2b83",
        "site 15568 22cdf056255139f62f51ddb746733dc439c71e7d062c53d98596a7eccaecafe3",
        "site 15575 6c169e01e69b5ea09a6f11999853d460b26a22deb7d4c3a3189c6b83cae2c51e",
        "site 15600 3ec282bc46a2ba09a0c59d29f71a92eee80680d15f18c230508145bfb6ab0194",
        "site 15602 063a2ff73c63a56a797541ed71c5d3470cdf7e33d99f875f7feff77d83bd7fb3",
        "site 15628 cb58edbdaeefb3881c9ab1e66f6686fbb4f28fc3c913ff753c423676b2bb2d17",
        "site 15642 5e0fd1af94cf0995462b2a30ebbb7ab833cf0c7ca59dbaa4ca9289410fedce07",
        "site 15654 998f6ec2440b1d38632b716f9fd5e6fe4af3263cb426c4011562652f5dea5809",
        "site 15660 1a1f939a35f2f67101f016a072ff9bf6935b5bdb20a7c6b2ea6fa699a118b1d2",
        "site 15694 a439d3db5cd7faa924b0881a27e4403e2a1bdb10119d4d41c39000b2304c0d97",
        "site 15702 7dada464ecfbbfec7364f0c9f8c5af077f2ded6cc3ef0baa4c1d42013095e69c",
        "site 15720 8a3303922e7c167ae5aa2b49b87fa283118dbdc70d59e0cd94143688d5078a35",
        "site 15743 4c21a0cc7798fdb7ce4f7231b4282d346d4e7208b8277cf44b0a17f1804f5148",
        "site 15746 1326410108d271766bb96abe3c3bd35342947bd14a37d4d7b1a8d4040cd4dc8d",
        "site 15763 582c2ebab8b96b3ce3d86ea1292466f83b37df6c221d0697877b42d5252a95f4",
        "site 15780 da7e0fcaac05b723fb68c2eddc212e9a8c166c4b8b328daf4ee3b3052982fdca",
        "site 15793 4e913e0e7bebe171f992fb74888334f83d86b19f25e3ea106372efdb8af9e458",
        "site 15832 b01a772b2a040c7f260a70150d15d282a6139e6bb5563e81d0d9f7e7ea7b1e4a",
        "site 15840 d4ecc04b593bae357576b14676bec02a5a1e2d9e657f006723d9f99333506641",
        "site 15853 9d2a9718e5fb08a6d6f1d1e684f3cffa6ed5940a8c5f66ca37fcb1967df84d9b",
        "site 15893 d720333700be724b5d8e7af2899d189e31698707f8b64211f51898c6f0041071",
        "site 15900 f51b58c98c0d19e875d9b58d105d5b9e178d55c4163d16a3efa4ae40990b6900",
        "site 15902 abe8d6078deca973de6aa6f807a272cfa251a972d363d730b4ce6310fd34d72b",
        "site 15935 1df48f1b5e27f771950e5f6a1d34422f550ccf194bc1903883a8d42c8f78aeda",
        "site 15960 ecf0256c5ef04de433886028581e46755a4e00d86d69177095e5e297bb9aff27",
        "site 15969 4b9dea2d3bdd90904f3499b55be5ae57724453868eca2b185145e8d1ffeed6ac",
        "site 15991 569829a0292d85c14e104bb4d43bb5d0073433ad35f343d4f610a0e2cb5cddd7",
        "site 16005 609bef0fc7ce2001dc18d79b58a85d3f8f85f56d46ae2f7ceeedf06440fbe6b4",
        "site 16008 7c09d0a8af42cc607a493bfd28251ae11b3fbd0d22704d0148be35842c1b4f5d",
        "site 16020 4704a61f25580ee0fb08d4d0ce1032eaa7ef56b09920146a6223fa10ddba8928",
        "site 16051 bfcf562068fc0fc4a5a335fe78e8b8dc7d2a8b13e7a927035528431a2057e053",
        "site 16080 4801b35d003649f98d5921f46a0b0126eb4c9fff80cda9da4cc7d49d75adca27",
        "site 16091 71a89fa4a947cb6f380b8884c41819473d062e8c2dfc517c137852f4796f29af",
        "site 16121 2711d4dda7d9c4c0f73ce1a53deb51e222b98cc7970ab224b97e8983bc8c0b9c",
        "site 16125 9ca01bfc0b15ba07be2d7dbd328901144cb23c209e6693548142728621733f9e",
        "site 16136 6c044d78301b07a3205a6e47e79e8dac661ddba9ac553977244d2a5afbdfe18c",
        "site 16140 8a6a45f8a6dec60a3a3c572ca3581b09e4487d4df70b005ad23c51bf1731b585",
        "site 16153 dce92fc788703648429331b0f33d1c52456d9b1d45322d18afc0be6042c4f719",
        "site 16161 f4042866b4dfc0ed8623b578eee6bdc455b536ad810764ba99ee06451c896fa9",
        "site 16182 80e247f3fcedbfafc0bc40d9723abc935b4c80ac89ebf56a4e17ed22779bcb6a",
        "site 16196 4a9519aa76d77f3e6d18cbfe8195de50efffe45ee12fccabb15c5c239a38dcd4",
        "site 16200 c9486561fe681a88f67b3cb2a0b2cca44e4873c4e3ea68b1b85b0846c54a6ab4",
        "site 16202 6281c981052cb8ce2f8b5ea2d700a3181546aefc98bb1388267a565703104ec0",
        "site 16208 22e4fd229a21e8613abe1048ea84e7259fb2f06611854c8b44e2e3e1160459fb",
        "site 16222 0051f06ecf7f11a1c0e01d603e6b1c8c0ed7a08fada2dadb3742765a01c10027",
        "site 16223 65470cf18f8f0ccf7c04c5fcc05ed904842e4c4495d61d199cb55cdf21c7d497",
        "site 16237 7408cfd76b6df2c77553bd3465832f372a72d083fe3c804901b74977fc7135f8",
        "site 16260 92438721ce4b43bb69571485e82eb5aa17cafe9b48146511434bd6af18debe42",
        "site 16261 b108b14f4d3e69ac7f93df510ba5c37930626c871a2c3f9f30ab4f54708fa2cd",
        "site 16267 a245b18dd2aee7c7d889c2cb592e75511f584f3d0f2f9ba3d4edebd306b3dd17",
        "site 16272 72e1893a0091af6e35567d12d91118962b905c7ade02fab8366c8a7e526df66a",
        "site 16276 4bb13929d5537de3402ebe5505bbd849cf5b21721eb87f4e1e1b2cd295182fa5",
        "site 16282 c268db938cb860a8660634d3296cb9f60d4acbe8b1256c361b15adaa7733f1a2",
        "site 16309 fa2b54c4c9e7ea0d29b9e076c86960655a7c21cadf27dbfe731ec97f06c2744a",
        "site 16316 6e5afc49fb316d10a7c9a03949b663cf1b6fc7ed402c7ffff0c3b68688e3c451",
        "site 16320 41970063c6b71f15b1d90cdc57e25b686ee7322ad000969c864e4a5053a8523a",
        "site 16330 8457c239c434606ee3333fb11d587938c9c98b6b7d31b2846f0d327027e7c8e5",
        "site 16336 2bc07c8a9144ed81e0d455775e75034c262c143f4d2f6cf40f78a1ce7c0064fd",
        "site 16337 5fd1d3a3493f9d7b6e938246275f572a5f6cf852a37363c06584102b7b0e4694",
        "site 16347 3ef514db27103c61e409faa09a9167bef6e54fd43bbd91c07e1214e9b470f378",
        "site 16369 6fe2033b6517feb5a5c47831ab54365740258ada54fec6b79738df0453e03f01",
        "site 16380 5661dd2333e2197663840c0c34ab2b3e08eef2173d164d180003b22582ce4657",
        "site 16384 6f5a5f24105650ce4c3b5f3dd6be75ef39bd09a3c8e29ed0f2ea20cf0711e1f2",
        "site 16391 c384bd5ca1c929e8984cb2ed7dcb3d0c2b4cb98cb5ff1ac6b62ad97619bec033",
        "site 16423 215bccae83e7edf42ad4fb59df7325f20a80c8120fd014ca2731340582cfd003",
        "site 16428 0186f81247c78ae26a57157c8e9f6ee2712895c658b4807c1799a4f3a7c17d9c",
        "site 16430 b76f20a199eb437964443b53c0db937c78100f1120b6fd135c0119260e750edd",
        "site 16437 7aeb3d1d3305151d85656c990a772406862f58aa886a0bd1f0528b09b82bb894",
        "site 16440 c477ec49ce9846759cf24dd841c28b4ae31f69dad2e0b95aa45504a25ec5d6c2",
        "site 16449 79e5904ec4b1f27bd2b4c76855e5eec0c738365de234a13fd3032f5d0f074f94",
        "site 16451 e3cbacd16671d4627947e00ee7065966a551972025a13874a605756ef5a6e435",
        "site 16488 7259cc4e7dd4f0705a456d4b37e2e8570b27e6eab8cb8892b6dfbe2e98bb6003",
        "site 16491 c5034f3756674201766393553da278c1628eda463722fc1258ceb83b15667845",
        "site 16499 e594120dbd4828a5f2288ef8c6abdfcc1f0028b67b5912b3e624d641883c2178",
        "site 16500 691365d17f98359338c06e368750a9131603980625af582e220e2969950c5b9b",
        "site 16510 7835d72860bb3cfabb621ec3a85d1f38384fab0032a6a98854a8708371652686",
        "site 16514 47daab8bd55fc61234d6ef97b0144e675ef74b2bf03e5efbe6cddfca4ecad175",
        "site 16529 31edb6449200f3a07dbec9db58aa70f949eb5b6e526ce9464d9d67d1288feb56",
        "site 16532 eaa4a85b02de93756f22324dca8c995df5a45b0dac3675c98aadbe9d74764fac",
        "site 16560 54e5b777b12cd853523c8e094b280e1418158247b37827ac1731ddce3fe8f323",
        "site 16565 e2012addd261e88e88b3e2d6317768f54ae37aeee184e92694f60b05e2816a28",
        "site 16573 acdef7b09debb201558610becc2fc663e9e7e9df732ed0f8f37bde4f2d5c0515",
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
