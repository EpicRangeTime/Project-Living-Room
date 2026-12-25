# Genesis Plus GX uses these source directories in libretro/Makefile.common.
file(TO_CMAKE_PATH "${GENESIS_PLUS_GX_SOURCE_DIR}" genesis)
set(gx_libretro "${genesis}/libretro")
set(gx_common "${gx_libretro}/libretro-common")
set(gx_zlib "${gx_libretro}/deps/zlib-1.2.11")
set(gx_core_dirs core core/z80 core/m68k core/ntsc core/sound core/sound/minimp3
    core/input_hw core/cd_hw core/cart_hw core/cart_hw/svp)
list(TRANSFORM gx_core_dirs PREPEND "${genesis}/")
foreach(dir IN LISTS gx_core_dirs)
    file(GLOB units CONFIGURE_DEPENDS "${dir}/*.c")
    list(APPEND gx_sources ${units})
endforeach()
file(GLOB gx_tremor CONFIGURE_DEPENDS "${genesis}/core/sound/tremor/*.c")
set(gx_shared
    streams/file_stream.c streams/file_stream_transforms.c compat/fopen_utf8.c
    compat/compat_snprintf.c compat/compat_strl.c compat/compat_strcasestr.c
    compat/compat_posix_string.c encodings/encoding_utf.c file/file_path.c
    file/retro_dirent.c lists/string_list.c lists/dir_list.c memmap/memalign.c
    string/stdstring.c vfs/vfs_implementation.c)
list(TRANSFORM gx_shared PREPEND "${gx_common}/")
set(gx_inflate adler32.c crc32.c inffast.c inflate.c inftrees.c zutil.c)
list(TRANSFORM gx_inflate PREPEND "${gx_zlib}/")
add_library(genesis_plus_gx_libretro STATIC ${gx_sources} ${gx_tremor} ${gx_shared} ${gx_inflate}
    "${gx_libretro}/libretro.c")
target_include_directories(genesis_plus_gx_libretro PRIVATE ${gx_core_dirs} "${gx_libretro}" "${gx_common}/include" "${gx_zlib}")
target_compile_definitions(genesis_plus_gx_libretro PRIVATE __LIBRETRO__ LSB_FIRST BYTE_ORDER=LITTLE_ENDIAN
    "INLINE=static inline" HAVE_ZLIB USE_LIBTREMOR USE_LIBRETRO_VFS ENABLE_SUB_68K_ADDRESS_ERROR_EXCEPTIONS
    USE_16BPP_RENDERING FRONTEND_SUPPORTS_RGB565 M68K_OVERCLOCK_SHIFT=20 Z80_OVERCLOCK_SHIFT=20
    HAVE_YM3438_CORE HAVE_OPLL_CORE MAXROMSIZE=33554432 GIT_VERSION="5d0164b")

# PicoDrive's portable build uses the FAME, CZ80, and SH2 interpreters.
file(TO_CMAKE_PATH "${PICODRIVE_SOURCE_DIR}" pico)
set(pico_shared "${pico}/platform/libretro/libretro-common")
set(pico_tremor "${pico}/platform/common/tremor")
set(pico_sources
    pico/pico.c pico/cart.c pico/memory.c pico/state.c pico/sek.c pico/z80if.c
    pico/videoport.c pico/draw2.c pico/draw.c pico/mode4.c pico/misc.c pico/eeprom.c
    pico/patch.c pico/debug.c pico/media.c pico/sms.c
    pico/cd/mcd.c pico/cd/memory.c pico/cd/sek.c pico/cd/cdc.c pico/cd/cdd.c
    pico/cd/cd_image.c pico/cd/cd_parse.c pico/cd/gfx.c pico/cd/gfx_dma.c
    pico/cd/misc.c pico/cd/pcm.c pico/cd/megasd.c
    pico/32x/32x.c pico/32x/memory.c pico/32x/draw.c pico/32x/sh2soc.c pico/32x/pwm.c
    pico/pico/pico.c pico/pico/memory.c pico/pico/xpcm.c
    pico/carthw/carthw.c pico/carthw/eeprom_spi.c
    pico/carthw/svp/svp.c pico/carthw/svp/memory.c pico/carthw/svp/ssp16.c
    pico/sound/sound.c pico/sound/resampler.c pico/sound/sn76496.c pico/sound/ym2612.c
    pico/sound/ym2413.c pico/sound/vgm.c pico/sound/mix.c
    cpu/fame/famec.c cpu/cz80/cz80.c cpu/drc/cmn.c cpu/sh2/sh2.c cpu/sh2/mame/sh2pico.c
    platform/libretro/libretro.c platform/common/mp3.c platform/common/mp3_sync.c
    platform/common/mp3_drmp3.c platform/common/ogg.c unzip/unzip.c
    zlib/gzio.c zlib/inffast.c zlib/inflate.c zlib/inftrees.c zlib/trees.c zlib/deflate.c
    zlib/crc32.c zlib/adler32.c zlib/zutil.c zlib/compress.c zlib/uncompr.c)
list(TRANSFORM pico_sources PREPEND "${pico}/")
set(pico_common_sources
    compat/compat_strcasestr.c compat/compat_strl.c compat/compat_posix_string.c compat/fopen_utf8.c
    formats/png/rpng.c streams/trans_stream.c streams/trans_stream_pipe.c streams/trans_stream_zlib.c
    file/file_path_io.c file/file_path.c vfs/vfs_implementation.c time/rtime.c
    string/stdstring.c encodings/encoding_utf.c streams/file_stream.c streams/file_stream_transforms.c
    memmap/memmap.c)
list(TRANSFORM pico_common_sources PREPEND "${pico_shared}/")
file(GLOB pico_tremor_sources CONFIGURE_DEPENDS "${pico_tremor}/*.c")
add_library(picodrive_libretro STATIC ${pico_sources} ${pico_common_sources} ${pico_tremor_sources})
target_include_directories(picodrive_libretro PRIVATE "${pico}" "${pico}/zlib" "${pico_tremor}"
    "${pico_shared}/include" "${pico_shared}/include/compat" "${pico_shared}/include/encodings"
    "${pico_shared}/include/formats" "${pico_shared}/include/streams"
    "${pico_shared}/include/string" "${pico_shared}/include/vfs")
target_compile_definitions(picodrive_libretro PRIVATE __LIBRETRO__ __WIN32__ __WIN32_LIBRETRO__
    USE_LIBRETRO_VFS HAVE_ZLIB USE_TREMOR EMU_F68K _USE_CZ80 REVISION="-dbdec26")
target_compile_options(picodrive_libretro PRIVATE -falign-functions=2)

