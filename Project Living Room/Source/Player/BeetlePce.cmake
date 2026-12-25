function(add_beetle_pce_core target source_dir module)
    file(TO_CMAKE_PATH "${source_dir}" source_dir)
    set(mednafen "${source_dir}/mednafen")
    set(common "${source_dir}/libretro-common")
    set(manifest "${source_dir}/Makefile.common")
    set_property(DIRECTORY APPEND PROPERTY CMAKE_CONFIGURE_DEPENDS "${manifest}")
    file(READ "${manifest}" makefile)
    string(REGEX MATCHALL "\\$\\((CORE_DIR|CORE_EMU_DIR|MEDNAFEN_DIR|CDROM_DIR|LIBRETRO_COMM_DIR)\\)/[A-Za-z0-9_./-]+\\.(cpp|c)"
        units "${makefile}")
    # These are optional upstream modules outside the cartridge player.
    list(FILTER units EXCLUDE REGEX "/(formats/(chd|7z|flac)/|encodings/encoding_(deflate|huffman|rzstd|xxh64)|CDAccess_CHD|cdrom/cdrom\\.c|vfs_implementation_(cdrom|uwp)|hes\\.cpp)")
    list(REMOVE_DUPLICATES units)
    set(sources)
    foreach(unit IN LISTS units)
        string(REPLACE "$(CORE_DIR)" "${source_dir}" unit "${unit}")
        string(REPLACE "$(CORE_EMU_DIR)" "${mednafen}/${module}" unit "${unit}")
        string(REPLACE "$(MEDNAFEN_DIR)" "${mednafen}" unit "${unit}")
        string(REPLACE "$(CDROM_DIR)" "${mednafen}/cdrom" unit "${unit}")
        string(REPLACE "$(LIBRETRO_COMM_DIR)" "${common}" unit "${unit}")
        list(APPEND sources "${unit}")
    endforeach()

    add_library(${target} STATIC ${sources})
    target_include_directories(${target} PRIVATE
        "${source_dir}" "${mednafen}" "${mednafen}/include" "${mednafen}/hw_sound"
        "${mednafen}/hw_cpu" "${mednafen}/hw_misc" "${common}/include")
    target_compile_definitions(${target} PRIVATE
        __LIBRETRO__ INLINE=inline STDC_HEADERS __STDC_LIMIT_MACROS MEDNAFEN_VERSION_NUMERIC=931
        _LOW_ACCURACY_ HAVE_NO_LANGEXTRA NEED_CD WANT_16BPP FRONTEND_SUPPORTS_RGB565)
    if(module STREQUAL "pce")
        target_compile_definitions(${target} PRIVATE WANT_PCE_EMU WANT_STEREO_SOUND PACKAGE="mednafen")
    else()
        # Fast's upstream build uses these decoders for its built-in core code.
        file(GLOB tremor CONFIGURE_DEPENDS "${mednafen}/tremor/*.c")
        target_sources(${target} PRIVATE ${tremor})
        target_compile_definitions(${target} PRIVATE WANT_PCE_FAST_EMU NEED_TREMOR)
    endif()
endfunction()

add_beetle_pce_core(beetle_pce_libretro "${BEETLE_PCE_SOURCE_DIR}" pce)
add_beetle_pce_core(beetle_pce_fast_libretro "${BEETLE_PCE_FAST_SOURCE_DIR}" pce_fast)
