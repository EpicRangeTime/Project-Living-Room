# Use the translation units listed by the pinned upstream Libretro port.
set(nestopia_common "${NESTOPIA_SOURCE_DIR}/libretro/libretro-common")
set(manifest "${NESTOPIA_SOURCE_DIR}/libretro/Makefile.common")
set_property(DIRECTORY APPEND PROPERTY CMAKE_CONFIGURE_DEPENDS "${manifest}")
file(STRINGS "${manifest}" nestopia_source_lines REGEX "^SOURCES_C(XX)?[ \t]+[+]=[ \t]+")
set(nestopia_sources)
foreach(line IN LISTS nestopia_source_lines)
    string(REGEX REPLACE "^[^=]+=[ \t]+" "" unit "${line}")
    string(REPLACE "$(CORE_DIR)" "${NESTOPIA_SOURCE_DIR}" unit "${unit}")
    string(REPLACE "$(LIBRETRO_COMM_DIR)" "${nestopia_common}" unit "${unit}")
    list(APPEND nestopia_sources "${unit}")
endforeach()

add_library(nestopia_libretro STATIC ${nestopia_sources})
target_include_directories(nestopia_libretro PRIVATE
    "${NESTOPIA_SOURCE_DIR}"
    "${NESTOPIA_SOURCE_DIR}/source"
    "${NESTOPIA_SOURCE_DIR}/libretro"
    "${nestopia_common}/include")
target_compile_definitions(nestopia_libretro PRIVATE __LIBRETRO__ NST_NO_ZLIB HAVE_NO_LANGEXTRA)
set_target_properties(nestopia_libretro PROPERTIES C_STANDARD 99 CXX_STANDARD 98)
