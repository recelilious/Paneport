// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The options of the FreeType that eng/mac/build-freetype.sh compiles: those of the release,
// without the ones that would add a decompressor's code, which comes under another license, or let
// an environment variable of the host change how a font looks (docs/design/fonts.md section 2).

#ifndef PANEPORT_FTOPTION_H
#define PANEPORT_FTOPTION_H

#include <freetype/config/ftoption.h>

#undef FT_CONFIG_OPTION_ENVIRONMENT_PROPERTIES
#undef FT_CONFIG_OPTION_USE_LZW
#undef FT_CONFIG_OPTION_USE_ZLIB
#undef FT_CONFIG_OPTION_SVG
#undef TT_CONFIG_OPTION_BDF

#endif
