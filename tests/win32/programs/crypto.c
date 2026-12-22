// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// crypto.exe: a program that imports crypt32.dll, as a Unity player does (stage L6). The loader
// maps crypt32 before main runs and ends the process when its DllMain refuses, so the first line
// says that the import loaded. The program then opens the store of the trusted root certificates
// and protects a secret with CryptProtectData, which both work without a network.

#include <stdbool.h>
#include <string.h>

#include <windows.h>

#include <wincrypt.h>

#include "test_output.h"

// The text that goes with the secret.
static const WCHAR k_description[] = L"Paneport's test secret";

// Whether the store of the trusted roots opens and holds a certificate at least. How many it holds
// depends on the system. Wine's crypt32 adds five of its own, so a pass does not show that the
// system's certificates arrived.
static void check_root_store(struct pp_test_run *run) {
    HCERTSTORE store = CertOpenSystemStoreW(0, L"ROOT");
    if (!pp_test_check(run, store != NULL, "crypto: the root store did not open")) {
        return;
    }
    const CERT_CONTEXT *first = CertEnumCertificatesInStore(store, NULL);
    if (first != NULL) {
        (void)CertFreeCertificateContext(first);
    }
    const bool closed = CertCloseStore(store, 0) != 0;
    pp_test_line(run, "crypto: the root store opens and holds a certificate: %s",
                 pp_test_verdict((first != NULL && closed) != 0));
    (void)pp_test_check(run, (first != NULL && closed) != 0, "crypto: the root store");
}

// Whether CryptUnprotectData gives back what CryptProtectData took, and refuses another salt.
static void check_protected_data(struct pp_test_run *run) {
    // The API takes both through pointers to writable bytes. The salt is what unlocks the secret.
    BYTE secret[] = "a saved game's key";
    BYTE entropy[] = "the game's own salt";
    DATA_BLOB plain = {(DWORD)sizeof secret, secret};
    DATA_BLOB salt = {(DWORD)sizeof entropy, entropy};
    DATA_BLOB sealed = {0, NULL};
    const bool was_sealed = CryptProtectData(&plain, k_description, &salt, NULL, NULL,
                                             CRYPTPROTECT_UI_FORBIDDEN, &sealed) != 0;
    if (!pp_test_check(run, was_sealed, "crypto: CryptProtectData failed")) {
        return;
    }

    DATA_BLOB opened = {0, NULL};
    WCHAR *description = NULL;
    const bool was_opened = CryptUnprotectData(&sealed, &description, &salt, NULL, NULL,
                                               CRYPTPROTECT_UI_FORBIDDEN, &opened) != 0;
    const bool same = (was_opened && opened.cbData == plain.cbData &&
                       memcmp(opened.pbData, secret, sizeof secret) == 0 && description != NULL &&
                       lstrcmpW(description, k_description) == 0) != 0;
    if (was_opened) {
        (void)LocalFree(opened.pbData);
        (void)LocalFree(description);
    }

    DATA_BLOB other = {0, NULL};
    const bool refused =
        CryptUnprotectData(&sealed, NULL, NULL, NULL, NULL, CRYPTPROTECT_UI_FORBIDDEN, &other) == 0;
    if (!refused) {
        (void)LocalFree(other.pbData);
    }
    (void)LocalFree(sealed.pbData);
    pp_test_line(run, "crypto: a protected secret comes back, and only with its salt: %s",
                 pp_test_verdict((same && refused) != 0));
    (void)pp_test_check(run, same, "crypto: CryptUnprotectData gave another secret");
    (void)pp_test_check(run, refused, "crypto: CryptUnprotectData took a missing salt");
}

int main(void) {
    struct pp_test_run run = {"crypto", 0U, false};
    pp_test_line(&run, "crypto: an %s build", PP_TEST_ARCHITECTURE);
    pp_test_line(&run, "crypto: crypt32.dll is loaded");
    check_root_store(&run);
    check_protected_data(&run);
    return pp_test_finish(&run, 0);
}
