// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// controls.exe: a dialog with the controls that every Windows has, made through the ANSI and
// through the Unicode calls, as a game's launcher or its settings window makes it (stage M7.3). The
// controls keep their state behind a pointer in their window, and the system tells their window
// procedures by address, so a 32-bit program shows here whether both arrive whole. The dialog ends
// while it is being set up, so it is never shown.

#include <stdbool.h>
#include <string.h>

#include <windows.h>

#include "test_output.h"

// The controls' numbers in the dialog.
enum {
    ID_EDIT = 101,
    ID_LIST,
    ID_COMBO,
    ID_CHECK,
    ID_LABEL,
};

// The atoms of the system's window classes in a dialog template.
enum {
    ATOM_BUTTON = 0x0080,
    ATOM_EDIT = 0x0081,
    ATOM_STATIC = 0x0082,
    ATOM_LIST = 0x0083,
    ATOM_COMBO = 0x0085,
};

// What the dialog returns when it ran to its end.
#define DIALOG_RESULT 42

// What the dialog's procedure works on.
typedef struct dialog_t {
    struct pp_test_run *run;
    const char *kind;
    bool ansi;
} dialog_t;

// The edit box's own procedure while it is replaced, and how often the program's one was called.
static WNDPROC s_edit_procedure;
static unsigned s_subclass_calls;

// --- The template ---------------------------------------------------------------------------

// A dialog template in memory: words, with each control's part at a multiple of four bytes.
typedef struct template_t {
    _Alignas(DWORD) WORD words[256];
    size_t used;
} template_t;

static void put(template_t *dialog, const void *data, size_t bytes) {
    memcpy(&dialog->words[dialog->used], data, bytes);
    dialog->used += bytes / sizeof(WORD);
}

static void put_word(template_t *dialog, WORD word) { put(dialog, &word, sizeof word); }

static void put_control(template_t *dialog, WORD id, WORD atom, DWORD style) {
    dialog->used += dialog->used % 2U;
    const DLGITEMTEMPLATE item = {
        .style = WS_CHILD | WS_VISIBLE | style,
        .x = 4,
        .y = (short)(4 + ((id - ID_EDIT) * 16)),
        .cx = 100,
        .cy = 14,
        .id = id,
    };
    // DLGITEMTEMPLATE ends at a multiple of two bytes, not of four.
    put(dialog, &item, sizeof item);
    put_word(dialog, 0xffffU);
    put_word(dialog, atom);
    put_word(dialog, 0U);
    put_word(dialog, 0U);
}

static void make_template(template_t *dialog) {
    memset(dialog, 0, sizeof *dialog);
    const DLGTEMPLATE header = {.style = WS_POPUP | WS_CAPTION, .cdit = 5U, .cx = 120, .cy = 90};
    put(dialog, &header, sizeof header);
    // No menu, the system's dialog class and no title.
    put_word(dialog, 0U);
    put_word(dialog, 0U);
    put_word(dialog, 0U);
    put_control(dialog, ID_EDIT, ATOM_EDIT, ES_AUTOHSCROLL);
    put_control(dialog, ID_LIST, ATOM_LIST, LBS_SORT);
    put_control(dialog, ID_COMBO, ATOM_COMBO, CBS_DROPDOWNLIST);
    put_control(dialog, ID_CHECK, ATOM_BUTTON, BS_AUTOCHECKBOX);
    put_control(dialog, ID_LABEL, ATOM_STATIC, SS_LEFT);
}

// --- The checks -----------------------------------------------------------------------------

static void report(const dialog_t *dialog, const char *what, bool passed) {
    pp_test_line(dialog->run, "controls: %s dialog: %s: %s", dialog->kind, what,
                 pp_test_verdict(passed));
    (void)pp_test_check(dialog->run, passed, "controls: a check of the dialog");
}

// Whether the control gives back the text that it took.
static bool keeps_text(const dialog_t *dialog, HWND control) {
    if (dialog->ansi) {
        char text[32] = "";
        return (SetWindowTextA(control, "Paneport 32") != 0 &&
                GetWindowTextA(control, text, (int)sizeof text) == 11 &&
                strcmp(text, "Paneport 32") == 0) != 0;
    }
    WCHAR text[32] = L"";
    return (SetWindowTextW(control, L"Paneport 32") != 0 &&
            GetWindowTextW(control, text, 32) == 11 && lstrcmpW(text, L"Paneport 32") == 0) != 0;
}

static LRESULT tell(const dialog_t *dialog, HWND control, UINT message, WPARAM first,
                    LPARAM second) {
    return dialog->ansi ? SendMessageA(control, message, first, second)
                        : SendMessageW(control, message, first, second);
}

// Whether a list that sorts puts "alpha" before "beta" and gives it back.
static bool list_sorts(const dialog_t *dialog, HWND list) {
    const void *beta = dialog->ansi ? (const void *)"beta" : (const void *)L"beta";
    const void *alpha = dialog->ansi ? (const void *)"alpha" : (const void *)L"alpha";
    if (tell(dialog, list, LB_ADDSTRING, 0, (LPARAM)beta) != 0 ||
        tell(dialog, list, LB_ADDSTRING, 0, (LPARAM)alpha) != 0 ||
        tell(dialog, list, LB_GETCOUNT, 0, 0) != 2) {
        return false;
    }
    WCHAR text[16] = L"";
    const LRESULT length = tell(dialog, list, LB_GETTEXT, 0, (LPARAM)text);
    const size_t bytes = dialog->ansi ? sizeof "alpha" : sizeof L"alpha";
    return (length == 5 && memcmp(text, alpha, bytes) == 0) != 0;
}

// Whether the combo box, which holds a list box of its own, selects its second entry.
static bool combo_selects(const dialog_t *dialog, HWND combo) {
    const void *first = dialog->ansi ? (const void *)"first" : (const void *)L"first";
    const void *second = dialog->ansi ? (const void *)"second" : (const void *)L"second";
    return (tell(dialog, combo, CB_ADDSTRING, 0, (LPARAM)first) == 0 &&
            tell(dialog, combo, CB_ADDSTRING, 0, (LPARAM)second) == 1 &&
            tell(dialog, combo, CB_SETCURSEL, 1, 0) == 1 &&
            tell(dialog, combo, CB_GETCURSEL, 0, 0) == 1) != 0;
}

static LRESULT CALLBACK edit_subclass(HWND window, UINT message, WPARAM first, LPARAM second) {
    if (message == WM_SETTEXT) {
        s_subclass_calls++;
    }
    return IsWindowUnicode(window) != 0
               ? CallWindowProcW(s_edit_procedure, window, message, first, second)
               : CallWindowProcA(s_edit_procedure, window, message, first, second);
}

// Whether a procedure of the program can take the place of the edit box's, call it, and leave.
static bool can_subclass(const dialog_t *dialog, HWND edit) {
    s_subclass_calls = 0U;
    const LONG_PTR replacement = (LONG_PTR)edit_subclass;
    const LONG_PTR original = dialog->ansi ? SetWindowLongPtrA(edit, GWLP_WNDPROC, replacement)
                                           : SetWindowLongPtrW(edit, GWLP_WNDPROC, replacement);
    memcpy((void *)&s_edit_procedure, &original, sizeof s_edit_procedure);
    if (original == 0) {
        return false;
    }
    const bool works = keeps_text(dialog, edit);
    const LONG_PTR last = dialog->ansi ? SetWindowLongPtrA(edit, GWLP_WNDPROC, original)
                                       : SetWindowLongPtrW(edit, GWLP_WNDPROC, original);
    return (works && s_subclass_calls == 1U && last == replacement && keeps_text(dialog, edit)) !=
           0;
}

static INT_PTR CALLBACK dialog_procedure(HWND window, UINT message, WPARAM first, LPARAM second) {
    (void)first;
    if (message != WM_INITDIALOG) {
        return FALSE;
    }
    const dialog_t *dialog = NULL;
    memcpy((void *)&dialog, &second, sizeof dialog);
    HWND edit = GetDlgItem(window, ID_EDIT);
    HWND check = GetDlgItem(window, ID_CHECK);
    report(dialog, "the edit box keeps its text", keeps_text(dialog, edit));
    report(dialog, "the list box sorts", list_sorts(dialog, GetDlgItem(window, ID_LIST)));
    report(dialog, "the combo box selects", combo_selects(dialog, GetDlgItem(window, ID_COMBO)));
    (void)tell(dialog, check, BM_SETCHECK, BST_CHECKED, 0);
    report(dialog, "the check box is checked",
           tell(dialog, check, BM_GETCHECK, 0, 0) == BST_CHECKED);
    report(dialog, "the label keeps its text", keeps_text(dialog, GetDlgItem(window, ID_LABEL)));
    report(dialog, "the edit box takes a procedure of the program", can_subclass(dialog, edit));
    (void)EndDialog(window, DIALOG_RESULT);
    return TRUE;
}

static void run_dialog(struct pp_test_run *run, bool ansi) {
    const dialog_t dialog = {run, ansi ? "an ANSI" : "a Unicode", ansi};
    template_t memory;
    make_template(&memory);
    const DLGTEMPLATE *header = (const DLGTEMPLATE *)memory.words;
    HINSTANCE instance = GetModuleHandleW(NULL);
    const INT_PTR result =
        ansi ? DialogBoxIndirectParamA(instance, header, NULL, dialog_procedure, (LPARAM)&dialog)
             : DialogBoxIndirectParamW(instance, header, NULL, dialog_procedure, (LPARAM)&dialog);
    report(&dialog, "it ends with its result", result == DIALOG_RESULT);
}

int main(void) {
    struct pp_test_run run = {"controls", 0U, false};
    pp_test_line(&run, "controls: an %s build", PP_TEST_ARCHITECTURE);
    run_dialog(&run, true);
    run_dialog(&run, false);
    return pp_test_finish(&run, 0);
}
