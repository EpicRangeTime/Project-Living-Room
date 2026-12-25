# Include the upstream Libretro translation units and bundled VFS support.
set(snes9x_common "${SNES9X_SOURCE_DIR}/libretro/libretro-common")
set(snes9x_manifest "${SNES9X_SOURCE_DIR}/libretro/Makefile.common")
set_property(DIRECTORY APPEND PROPERTY CMAKE_CONFIGURE_DEPENDS "${snes9x_manifest}")
file(READ "${snes9x_manifest}" snes9x_makefile)
string(REGEX MATCHALL "\\$\\((CORE_DIR|LIBRETRO_COMM_DIR)\\)/[A-Za-z0-9_./-]+\\.(cpp|c)"
    snes9x_units "${snes9x_makefile}")
set(snes9x_sources)
foreach(unit IN LISTS snes9x_units)
    string(REPLACE "$(CORE_DIR)" "${SNES9X_SOURCE_DIR}" unit "${unit}")
    string(REPLACE "$(LIBRETRO_COMM_DIR)" "${snes9x_common}" unit "${unit}")
    list(APPEND snes9x_sources "${unit}")
endforeach()

add_library(snes9x_libretro STATIC ${snes9x_sources})
target_include_directories(snes9x_libretro PRIVATE
    "${SNES9X_SOURCE_DIR}"
    "${SNES9X_SOURCE_DIR}/libretro"
    "${SNES9X_SOURCE_DIR}/apu"
    "${SNES9X_SOURCE_DIR}/apu/bapu"
    "${snes9x_common}/include")
target_compile_definitions(snes9x_libretro PRIVATE
    __LIBRETRO__ ALLOW_CPU_OVERCLOCK SKIP_STDIO_REDEFINES HAVE_STRINGS_H HAVE_NO_LANGEXTRA)
if(MINGW)
    target_compile_options(snes9x_libretro PRIVATE -fno-strict-aliasing)
endif()
