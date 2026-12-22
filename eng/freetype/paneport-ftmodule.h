// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The modules of FreeType that eng/mac/build-freetype.sh compiles, in the form that FreeType's
// ftinit.c includes, once for each use of the list, so this file has no include guard: the
// TrueType, Type 1, CFF and Windows bitmap font drivers with the helpers that they need, and the
// two renderers. Windows has no automatic hinter of FreeType's kind, so there is none here either
// (docs/design/fonts.md section 2).

FT_USE_MODULE(FT_Driver_ClassRec, tt_driver_class)
FT_USE_MODULE(FT_Driver_ClassRec, t1_driver_class)
FT_USE_MODULE(FT_Driver_ClassRec, cff_driver_class)
FT_USE_MODULE(FT_Driver_ClassRec, winfnt_driver_class)
FT_USE_MODULE(FT_Module_Class, psaux_module_class)
FT_USE_MODULE(FT_Module_Class, psnames_module_class)
FT_USE_MODULE(FT_Module_Class, pshinter_module_class)
FT_USE_MODULE(FT_Module_Class, sfnt_module_class)
FT_USE_MODULE(FT_Renderer_Class, ft_smooth_renderer_class)
FT_USE_MODULE(FT_Renderer_Class, ft_raster1_renderer_class)
