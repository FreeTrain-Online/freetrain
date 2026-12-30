"""Recorded binary and SOAP save samples shared by the legacy format tools."""

# Owner samples are identified by hash; the path is only where to look for them.
KNOWN_SAMPLES = {
    '35b24fae1b40e5004ca46e9968dd34f3da61d5e6009f8ea1b4f60d256a7b9313':
        ('exav-0.4', 'tmp/000-001-sample-save/データ０１.ftgd'),
    '8991dbba1b2f73c14eb921e3dcb4a69d2bce26e45d81c5e318bc19c20e061263':
        ('exav-0.6.2', 'tmp/チョココロネB400x600x16.ftgd'),
    # Owner-made with ExAV 2.1.1.12 on Windows XP, 16 December 2026: a 127×127 world with
    # edited terrain, track, two stations with platforms and the starter trains. Committed
    # (bundled content only); the two samples above are third-party cities and stay untracked.
    '1465fdca1a29773356307e6bea503cb4eab88fc11a5ab4e96838f0f16da00c55':
        ('exav-2.1.1.12', 'tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd'),
    # The same owner world with optional V2 buildings added: five placed commercial
    # structures and two ContribEx (MultiSelectorController) construction sites.
    '15da9b28bb00055359ffaff54177716614b94b1f18f4dc0af54117cfed81b9fd':
        ('exav-2.1.1.12-buildings', 'tests/fixtures/legacy-samples/exav-2.1.1.12-buildings.ftgd'),
    # The buildings world grown further, 17 December 2026: a bundled SoccerStadium with its
    # special listener, population, played and upcoming games and season timers (the first real
    # stadium; P10-07a's stadium layouts were source-derived), more V2 structures and sites.
    '1435123a358f137ec8eb168b3f8e462d5dbba9f732326773825c019b1cc4a983':
        ('exav-2.1.1.12-stadium', 'tests/fixtures/legacy-samples/exav-2.1.1.12-stadium.ftgd'),
}
# SoapFormatter saves have no Python reader; the C# reader checks each against the binary
# save of the same world (LegacySaveReaderTests). worldMemberDifferences lists the World
# members the owner changed between the two saves (the world name only).
SOAP_SAMPLES = {
    '83652f43ad937c5a47312f8b0d693df514fb3217f32ffb990cea31ffb235d338': dict(
        label='exav-2.1.1.12-soap', localPath='tests/fixtures/legacy-samples/exav-2.1.1.12.ftgt',
        pairedBinarySha256='1465fdca1a29773356307e6bea503cb4eab88fc11a5ab4e96838f0f16da00c55',
        worldMemberDifferences=['name']),
    '01b16ad6f754e34ce95622cb6d4a00c886f80f57175cbf0e9a5f4e60a099b52e': dict(
        label='exav-2.1.1.12-buildings-soap', localPath='tests/fixtures/legacy-samples/exav-2.1.1.12-buildings.ftgt',
        pairedBinarySha256='15da9b28bb00055359ffaff54177716614b94b1f18f4dc0af54117cfed81b9fd',
        worldMemberDifferences=['name']),
    '9f9e777a8288354812099a326d5726357774d8f9301f30beb1c648370283f0da': dict(
        label='exav-2.1.1.12-stadium-soap', localPath='tests/fixtures/legacy-samples/exav-2.1.1.12-stadium.ftgt',
        pairedBinarySha256='1435123a358f137ec8eb168b3f8e462d5dbba9f732326773825c019b1cc4a983',
        worldMemberDifferences=['name']),
}
