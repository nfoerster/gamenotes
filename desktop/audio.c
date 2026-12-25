// One recorder per process. Keep the realtime callback independent of .NET and disk I/O.
#define MA_NO_DECODING
#define MA_NO_ENCODING
#define MA_NO_RESOURCE_MANAGER
#define MA_NO_NODE_GRAPH
#define MA_NO_ENGINE
#define MA_NO_NULL
#define MINIAUDIO_IMPLEMENTATION
#include "miniaudio.h"
#include <stdatomic.h>

static ma_context ctx;
static ma_device mic, speaker;
static ma_device_info *devices;
static ma_uint32 count;
static int initialized, can_play;
static ma_pcm_rb audio;
static atomic_int lost, sound;
static int position, order;

int gn_devices(void) {
    if (!initialized) {
        if (ma_context_init(NULL, 0, NULL, &ctx) != MA_SUCCESS) return -1;
        initialized = 1;
    }
    if (ma_context_get_devices(&ctx, NULL, NULL, &devices, &count) != MA_SUCCESS) return -1;
    return (int)count;
}

const char *gn_name(int id) {
    return id >= 0 && id < (int)count ? devices[id].name : NULL;
}

static void record_pcm(ma_device *d, void *out, const void *input, ma_uint32 frames) {
    const short *src = input;
    while (frames) {
        ma_uint32 n = frames;
        void *dest;
        if (ma_pcm_rb_acquire_write(&audio, &n, &dest) != MA_SUCCESS || !n) {
            atomic_store(&lost, 1);
            return;
        }
        memcpy(dest, src, n * sizeof(short));
        ma_pcm_rb_commit_write(&audio, n);
        src += n;
        frames -= n;
    }
}

static void play_chime(ma_device *d, void *output, const void *in, ma_uint32 frames) {
    float *dest = output;
    int next = atomic_exchange(&sound, 0);
    if (next) { order = next; position = 0; }
    for (ma_uint32 i = 0; i < frames; ++i) {
        if (!order || position >= 3200) { dest[i] = 0; continue; }
        double hz = ((position < 1600) == (order > 0)) ? 660 : 990;
        int j = position++ % 1600;
        dest[i] = (float)(0.16 * sin(j * 6.283185307 * hz / 16000) * sin(j * 3.141592654 / 1600));
    }
}

void gn_chime(int direction) { atomic_store(&sound, direction); }

int gn_start(int id, int chimes) {
    if (!initialized || id >= (int)count) return 0;
    if (ma_pcm_rb_init(ma_format_s16, 1, 16000*15, NULL, NULL, &audio) != MA_SUCCESS) return 0;
    atomic_store(&lost, 0);
    ma_device_config cfg = ma_device_config_init(ma_device_type_capture);
    cfg.capture.pDeviceID = id < 0 ? NULL : &devices[id].id;
    cfg.capture.format = ma_format_s16;
    cfg.capture.channels = 1;
    cfg.sampleRate = 16000;
    cfg.dataCallback = record_pcm;
    if (ma_device_init(&ctx, &cfg, &mic) != MA_SUCCESS) goto fail;
    if (ma_device_start(&mic) != MA_SUCCESS) { ma_device_uninit(&mic); goto fail; }
    can_play = order = 0;
    atomic_store(&sound, 0);
    if (chimes) {
        cfg = ma_device_config_init(ma_device_type_playback);
        cfg.playback.format = ma_format_f32;
        cfg.playback.channels = 1;
        cfg.sampleRate = 16000;
        cfg.dataCallback = play_chime;
        if (ma_device_init(&ctx, &cfg, &speaker) == MA_SUCCESS) {
            if (ma_device_start(&speaker) == MA_SUCCESS) can_play = 1;
            else ma_device_uninit(&speaker);
        }
    }
    return 1;
fail:
    ma_pcm_rb_uninit(&audio);
    return 0;
}

int gn_read(short *chunk) {
    if (atomic_load(&lost)) return -1;
    if (ma_pcm_rb_available_read(&audio) < 1600) return 0;
    for (ma_uint32 left = 1600; left; ) {
        void *src;
        ma_uint32 n = left;
        if (ma_pcm_rb_acquire_read(&audio, &n, &src) != MA_SUCCESS || !n) return -1;
        memcpy(chunk, src, n * sizeof(short));
        ma_pcm_rb_commit_read(&audio, n);
        chunk += n;
        left -= n;
    }
    return 1;
}

void gn_stop(void) {
    ma_device_uninit(&mic);
    if (can_play) ma_device_uninit(&speaker);
    ma_pcm_rb_uninit(&audio);
}
