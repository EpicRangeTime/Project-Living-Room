# Keep the source list aligned with the pinned upstream Libretro build.
set(stella_core "${STELLA_SOURCE_DIR}/src")
set(stella_common "${STELLA_SOURCE_DIR}/libretro-common")
set(stella_manifest "${stella_core}/os/libretro/Makefile.common")
set_property(DIRECTORY APPEND PROPERTY CMAKE_CONFIGURE_DEPENDS "${stella_manifest}")
file(READ "${stella_manifest}" stella_makefile)
string(REGEX MATCHALL "\\$\\((CORE_DIR|LIBRETRO_COMM_DIR)\\)/[A-Za-z0-9_./-]+\\.(cxx|c)"
    stella_units "${stella_makefile}")
set(stella_sources)
foreach(unit IN LISTS stella_units)
    string(REPLACE "$(CORE_DIR)" "${stella_core}" unit "${unit}")
    string(REPLACE "$(LIBRETRO_COMM_DIR)" "${stella_common}" unit "${unit}")
    list(APPEND stella_sources "${unit}")
endforeach()

add_library(stella_libretro STATIC ${stella_sources})
target_compile_features(stella_libretro PRIVATE cxx_std_17)
target_include_directories(stella_libretro PRIVATE
    "${stella_core}" "${stella_core}/os/libretro"
    "${stella_core}/emucore" "${stella_core}/emucore/tia"
    "${stella_core}/common" "${stella_core}/common/audio" "${stella_core}/common/tv_filters"
    "${stella_core}/common/repository/sqlite" "${stella_core}/lib/sqlite"
    "${stella_common}/include")
target_compile_definitions(stella_libretro PRIVATE __LIB_RETRO__ SOUND_SUPPORT HAVE_STDINT_H HAVE_STRINGS_H)
