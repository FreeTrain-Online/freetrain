// Offline MIDI -> seamless-loop float32 stereo WAV renderer on libOPNMIDI (BGM, see
// doc/web-audio-policy.md). Built and run by tools/assets/render-bgm.py --render against a
// separate libOPNMIDI checkout; libOPNMIDI is not vendored in this repository.
// usage: render <bank.wopn> <emulator-id> <chips> <rate> <period-ticks> <tail-s> <in.mid> <out.wav>
//
// Renders the song once (sequencer loop disabled) plus <tail-s> seconds of release,
// then wraps everything past the loop period back onto the start (overlap-add), so the
// output is exactly one loop period that repeats seamlessly: what a whole-file rewind
// loop (ExAV's DirectShow EC_COMPLETE rewind) sounds like from the second pass on.
// <period-ticks> is the loop length in MIDI ticks (0 = the sequencer's song length);
// it is converted with the file's single tempo, passed as <us-per-quarter>/<division>
// through the environment variables USPQ and DIV. PERIOD_FRAMES supplies the
// integrated tempo-map duration for files with multiple tempo changes.
#include <opnmidi.h>
#include <cstdio>
#include <cstdlib>
#include <cstdint>
#include <cmath>
#include <vector>
#include <algorithm>

static void put32(FILE *f, uint32_t v) { fwrite(&v, 4, 1, f); }
static void put16(FILE *f, uint16_t v) { fwrite(&v, 2, 1, f); }

int main(int argc, char **argv) {
    if (argc != 9) {
        std::fprintf(stderr, "usage: render bank emu chips rate period-ticks tail-s in.mid out.wav\n");
        return 2;
    }
    const char *bank = argv[1];
    int emu = std::atoi(argv[2]), chips = std::atoi(argv[3]);
    long rate = std::atol(argv[4]);
    long periodTicks = std::atol(argv[5]);
    double tail = std::atof(argv[6]);

    OPN2_MIDIPlayer *d = opn2_init(rate);
    if (!d) { std::fprintf(stderr, "init: %s\n", opn2_errorString()); return 1; }
    if (opn2_switchEmulator(d, emu) != 0) { std::fprintf(stderr, "emu: %s\n", opn2_errorInfo(d)); return 1; }
    if (opn2_setNumChips(d, chips) != 0) { std::fprintf(stderr, "chips: %s\n", opn2_errorInfo(d)); return 1; }
    if (opn2_openBankFile(d, bank) != 0) { std::fprintf(stderr, "bank: %s\n", opn2_errorInfo(d)); return 1; }
    opn2_setLoopEnabled(d, 0);
    if (opn2_openFile(d, argv[7]) != 0) { std::fprintf(stderr, "midi: %s\n", opn2_errorInfo(d)); return 1; }

    // totalTimeLength includes the sequencer's 1 s post-song wait (m_postSongWaitDelay)
    // and ends at the last channel event, not at the last End-of-Track meta event.
    double songLen = opn2_totalTimeLength(d) - 1.0;
    double period = songLen;
    if (periodTicks > 0) {
        const char *uspq = std::getenv("USPQ"), *div = std::getenv("DIV");
        if (!uspq || !div) { std::fprintf(stderr, "USPQ and DIV are required with period-ticks\n"); return 2; }
        period = periodTicks * (std::atof(uspq) / 1e6) / std::atof(div);
    }
    const char *explicitFrames = std::getenv("PERIOD_FRAMES");
    const long periodFrames = explicitFrames ? std::atol(explicitFrames) : (long)std::llround(period * rate);
    if (periodFrames <= 0) {
        std::fprintf(stderr, "loop period must be positive\n");
        return 2;
    }
    if (explicitFrames) period = (double)periodFrames / rate;
    const long total = (long)std::llround((std::max(songLen, period) + tail) * rate);
    std::fprintf(stdout, "emulator=%s chips=%d obtained=%d song=%.6f s period=%.6f s (%ld frames)\n",
                 opn2_chipEmulatorName(d), chips, opn2_getNumChipsObtained(d), songLen, period, periodFrames);

    std::vector<float> raw((size_t)total * 2, 0.0f);
    OPNMIDI_AudioFormat fmt = {OPNMIDI_SampleType_F32, sizeof(float), 2 * sizeof(float)};
    long done = 0;
    const int chunk = 1024;  // frames
    while (done < total) {
        int n = (int)std::min<long>(chunk, total - done);
        int got = opn2_playFormat(d, n * 2,
                                  (OPN2_UInt8 *)&raw[done * 2], (OPN2_UInt8 *)&raw[done * 2 + 1], &fmt);
        if (got <= 0)  // sequencer finished (after its 1 s post-song wait): keep the chips' release running
            got = opn2_generateFormat(d, n * 2,
                                      (OPN2_UInt8 *)&raw[done * 2], (OPN2_UInt8 *)&raw[done * 2 + 1], &fmt);
        if (got <= 0) break;
        done += got / 2;
    }
    opn2_close(d);

    // Residual level in the last 0.25 s of the rendered tail: must be ~silent, or tail is too short.
    double tailRms = 0; long tn = std::min<long>(rate / 4, done);
    for (long i = (done - tn) * 2; i < done * 2; i++) tailRms += (double)raw[i] * raw[i];
    tailRms = std::sqrt(tailRms / std::max<long>(1, tn * 2));

    std::vector<float> loop((size_t)periodFrames * 2, 0.0f);
    for (long i = 0; i < done; i++) {
        long k = i % periodFrames;
        loop[k * 2] += raw[i * 2];
        loop[k * 2 + 1] += raw[i * 2 + 1];
    }
    float peak = 0;
    for (float v : loop) peak = std::fmax(peak, std::fabs(v));
    std::fprintf(stdout, "rendered=%ld frames tailRms=%.2e (%.1f dBFS) loopPeak=%.4f\n",
                 done, tailRms, 20 * std::log10(std::max(tailRms, 1e-12)), peak);

    FILE *f = std::fopen(argv[8], "wb");
    uint32_t data = (uint32_t)(periodFrames * 2 * sizeof(float));
    fwrite("RIFF", 1, 4, f); put32(f, 36 + data); fwrite("WAVEfmt ", 1, 8, f);
    put32(f, 16); put16(f, 3); put16(f, 2); put32(f, (uint32_t)rate);
    put32(f, (uint32_t)(rate * 2 * sizeof(float))); put16(f, 2 * sizeof(float)); put16(f, 32);
    fwrite("data", 1, 4, f); put32(f, data);
    fwrite(loop.data(), sizeof(float), (size_t)periodFrames * 2, f);
    std::fclose(f);
    return 0;
}
