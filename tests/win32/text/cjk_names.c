// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "cjk_names.h"

#include <wchar.h>

const WCHAR *const pp_cjk_names[] = {
    L"SimSun",
    L"宋体",
    L"NSimSun",
    L"新宋体",
    L"SimHei",
    L"黑体",
    L"KaiTi",
    L"楷体",
    L"KaiTi_GB2312",
    L"楷体_GB2312",
    L"FangSong",
    L"仿宋",
    L"FangSong_GB2312",
    L"仿宋_GB2312",
    L"Microsoft YaHei",
    L"微软雅黑",
    L"Microsoft YaHei UI",
    L"Microsoft YaHei Light",
    L"微软雅黑 Light",
    L"DengXian",
    L"等线",
    L"MingLiU",
    L"細明體",
    L"PMingLiU",
    L"新細明體",
    L"DFKai-SB",
    L"標楷體",
    L"MingLiU_HKSCS",
    L"細明體_HKSCS",
    L"Microsoft JhengHei",
    L"微軟正黑體",
    L"Microsoft JhengHei UI",
    L"MS Gothic",
    L"ＭＳ ゴシック",
    L"MS ゴシック",
    L"MS PGothic",
    L"ＭＳ Ｐゴシック",
    L"MS Pゴシック",
    L"MS UI Gothic",
    L"MS Mincho",
    L"ＭＳ 明朝",
    L"MS 明朝",
    L"MS PMincho",
    L"ＭＳ Ｐ明朝",
    L"MS P明朝",
    L"Meiryo",
    L"メイリオ",
    L"Meiryo UI",
    L"Yu Gothic",
    L"游ゴシック",
    L"Yu Gothic UI",
    L"Yu Mincho",
    L"游明朝",
    L"Gulim",
    L"굴림",
    L"GulimChe",
    L"굴림체",
    L"Dotum",
    L"돋움",
    L"DotumChe",
    L"돋움체",
    L"Batang",
    L"바탕",
    L"BatangChe",
    L"바탕체",
    L"Gungsuh",
    L"궁서",
    L"GungsuhChe",
    L"궁서체",
    L"Malgun Gothic",
    L"맑은 고딕",
};

const size_t pp_cjk_name_count = sizeof(pp_cjk_names) / sizeof(pp_cjk_names[0]);

bool pp_is_cjk_family(const WCHAR *family) {
    static const WCHAR *const noto[] = {
        L"Noto Sans CJK JP",      L"Noto Sans CJK KR",      L"Noto Sans CJK SC",
        L"Noto Sans CJK TC",      L"Noto Sans CJK HK",      L"Noto Sans Mono CJK JP",
        L"Noto Sans Mono CJK KR", L"Noto Sans Mono CJK SC", L"Noto Sans Mono CJK TC",
        L"Noto Sans Mono CJK HK",
    };
    for (size_t i = 0U; i < pp_cjk_name_count; i++) {
        if (_wcsicmp(family, pp_cjk_names[i]) == 0) {
            return true;
        }
    }
    for (size_t i = 0U; i < sizeof(noto) / sizeof(noto[0]); i++) {
        if (_wcsicmp(family, noto[i]) == 0) {
            return true;
        }
    }
    return false;
}

static int CALLBACK count_family(const LOGFONTW *font, const TEXTMETRICW *metrics, DWORD type,
                                 LPARAM parameter) {
    (void)font;
    (void)metrics;
    (void)type;
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the parameter is the address of the count.
    (*(unsigned *)parameter)++;
    return 1;
}

bool pp_has_family(HDC context, const WCHAR *family) {
    LOGFONTW wanted = {.lfCharSet = DEFAULT_CHARSET};
    (void)wcsncpy(wanted.lfFaceName, family, LF_FACESIZE - 1);
    unsigned count = 0U;
    (void)EnumFontFamiliesExW(context, &wanted, count_family, (LPARAM)&count, 0U);
    return count > 0U;
}

const WCHAR *pp_session_dialog_font(unsigned code_page) {
    switch (code_page) {
    case 936U:
        return L"SimSun";
    case 949U:
        return L"Gulim";
    case 950U:
        return L"PMingLiU";
    default:
        return L"MS UI Gothic";
    }
}
