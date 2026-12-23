// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// tls.exe, the test program of TLS and certificates (docs/design/tls.md). It makes a key and a
// certificate for "localhost" that nobody else knows, serves TLS with them on the loopback
// interface through Schannel, and connects to itself. No request leaves the machine, and no line
// names an address or a port. Without an argument it checks:
//
//   Schannel   a handshake in which the client offers an application protocol, data both ways in
//              several records, and the certificate that the client is shown
//   crypt32    that the chain of that certificate is refused, and accepted by an engine that has
//              the certificate as its root
//   winhttp    that a request over HTTPS is refused before it is sent, and that it is answered
//              once the program says to ignore the unknown issuer
//
// With the argument "host-roots" it checks that a root which the system trusts and Wine's root
// store lacks is found when a chain needs it. It takes a root out of the store for that, so this
// part runs only under Wine, where the store is that of the prefix.

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

// winsock2.h comes before windows.h, which would bring in the first version of Winsock.
#include <winsock2.h>

#include <windows.h>

#define SECURITY_WIN32
#include <schannel.h>
#include <security.h>
#include <wincrypt.h>
#include <winhttp.h>

#include "test_output.h"

#define HOST_NAME L"localhost"
#define KEY_BITS 2048U
#define CONTAINER_MAX 64U

// The largest record is 16 KiB of data and at most 2 KiB around it (RFC 5246 section 6.2.3).
#define DATA_MAX 16384U
#define RECORD_MAX 20000U

// More than two records' worth, so that the data does not fit in one call.
#define PAYLOAD_SIZE 40000U
#define COMMAND "DATA"
#define COMMAND_LENGTH 4U
#define REQUEST_MAX (COMMAND_LENGTH + PAYLOAD_SIZE + DATA_MAX)

#define BODY "paneport"
#define BODY_LENGTH 8U
#define RESPONSE "HTTP/1.1 200 OK\r\nContent-Length: 8\r\nConnection: close\r\n\r\n" BODY

#define PROTOCOL "http/1.1"
#define PROTOCOL_LENGTH 8U

// How long a step may wait for the other side. It only bounds a run that fails.
#define TIMEOUT_MS 30000
#define TIMEOUT_SECONDS 30

// How many roots of the store the host is asked about. Wine brings five of its own, which a host
// need not trust.
#define ROOTS_TRIED_MAX 16U

// One side of a TLS connection.
struct peer {
    SOCKET socket;
    CtxtHandle context;
    SecPkgContext_StreamSizes sizes;
    bool is_server;
    bool has_context;
    DWORD used;                // the bytes in received that no call has taken yet
    BYTE received[RECORD_MAX]; // as they came, so still encrypted
    BYTE record[RECORD_MAX];
};

// The server's side of one connection. The thread that serves it owns it until it ends.
struct service {
    SOCKET listener;
    CredHandle *credentials;
    struct peer peer;
    bool protocol_offered;
    bool handshake_done;
    bool answered;
    DWORD request_size;
    BYTE request[REQUEST_MAX];
};

// The identity that the program makes for itself.
struct identity {
    WCHAR container[CONTAINER_MAX];
    HCRYPTPROV provider;
    const CERT_CONTEXT *certificate;
};

static struct service g_service;
static struct peer g_client;
static BYTE g_payload[COMMAND_LENGTH + PAYLOAD_SIZE];
static BYTE g_echo[PAYLOAD_SIZE + DATA_MAX];

// What a program offers in SECBUFFER_APPLICATION_PROTOCOLS: SEC_APPLICATION_PROTOCOLS with one
// list, whose one entry is a length byte and the name.
struct offered_protocols {
    ULONG lists_size;
    ULONG extension;
    USHORT list_size;
    BYTE name_length;
    char name[PROTOCOL_LENGTH];
};
static struct offered_protocols g_protocols = {
    sizeof(ULONG) + sizeof(USHORT) + 1U + PROTOCOL_LENGTH,
    SecApplicationProtocolNegotiationExt_ALPN,
    1U + PROTOCOL_LENGTH,
    PROTOCOL_LENGTH,
    {'h', 't', 't', 'p', '/', '1', '.', '1'},
};
#define OFFERED_SIZE (offsetof(struct offered_protocols, name) + PROTOCOL_LENGTH)

// ---------------------------------------------------------------------------------------------
// TLS through Schannel
// ---------------------------------------------------------------------------------------------

static bool send_all(SOCKET socket, const void *data, DWORD size) {
    const char *next = data;
    while (size > 0) {
        const int sent = send(socket, next, (int)size, 0);
        if (sent <= 0) {
            return false;
        }
        next += sent;
        size -= (DWORD)sent;
    }
    return true;
}

// Reads what has come, after the bytes that still wait. False when the other side has closed the
// connection, stays silent, or sends more than a record without completing it.
static bool receive_more(struct peer *peer) {
    if (peer->used >= RECORD_MAX) {
        return false;
    }
    const int count =
        recv(peer->socket, (char *)peer->received + peer->used, (int)(RECORD_MAX - peer->used), 0);
    if (count <= 0) {
        return false;
    }
    peer->used += (DWORD)count;
    return true;
}

// Keeps the last count bytes of what was received, which belong to the next record.
static void keep_last(struct peer *peer, DWORD count) {
    memmove(peer->received, peer->received + peer->used - count, count);
    peer->used = count;
}

// One call of the handshake with the input in buffers, which sends what Schannel answers.
static SECURITY_STATUS handshake_step(struct peer *peer, CredHandle *credentials,
                                      SecBufferDesc *input) {
    SecBuffer token = {0, SECBUFFER_TOKEN, NULL};
    SecBufferDesc output = {SECBUFFER_VERSION, 1, &token};
    ULONG attributes = 0;
    TimeStamp expiry;
    SECURITY_STATUS status = SEC_E_INTERNAL_ERROR;
    CtxtHandle *context = peer->has_context ? &peer->context : NULL;

    if (peer->is_server) {
        status = AcceptSecurityContext(credentials, context, input,
                                       ASC_REQ_ALLOCATE_MEMORY | ASC_REQ_CONFIDENTIALITY |
                                           ASC_REQ_STREAM,
                                       0, &peer->context, &output, &attributes, &expiry);
    } else {
        WCHAR target[] = HOST_NAME;
        status = InitializeSecurityContextW(credentials, context, target,
                                            ISC_REQ_ALLOCATE_MEMORY | ISC_REQ_CONFIDENTIALITY |
                                                ISC_REQ_STREAM | ISC_REQ_MANUAL_CRED_VALIDATION,
                                            0, 0, input, 0, &peer->context, &output, &attributes,
                                            &expiry);
    }
    if (status == SEC_E_OK || status == SEC_I_CONTINUE_NEEDED) {
        peer->has_context = true;
    }
    if (token.pvBuffer != NULL) {
        const bool sent = send_all(peer->socket, token.pvBuffer, token.cbBuffer);
        (void)FreeContextBuffer(token.pvBuffer);
        if (!sent) {
            return SEC_E_INTERNAL_ERROR;
        }
    }
    return status;
}

static SECURITY_STATUS handshake(struct peer *peer, CredHandle *credentials) {
    SECURITY_STATUS status = SEC_I_CONTINUE_NEEDED;
    bool is_incomplete = false;
    if (!peer->is_server) {
        SecBuffer first = {OFFERED_SIZE, SECBUFFER_APPLICATION_PROTOCOLS, &g_protocols};
        SecBufferDesc input = {SECBUFFER_VERSION, 1, &first};
        status = handshake_step(peer, credentials, &input);
    }
    while (status == SEC_I_CONTINUE_NEEDED || status == SEC_E_INCOMPLETE_MESSAGE) {
        if ((is_incomplete || peer->used == 0) && !receive_more(peer)) {
            return SEC_E_INCOMPLETE_MESSAGE;
        }
        SecBuffer buffers[2] = {
            {peer->used, SECBUFFER_TOKEN, peer->received},
            {0, SECBUFFER_EMPTY, NULL},
        };
        SecBufferDesc input = {SECBUFFER_VERSION, 2, buffers};
        status = handshake_step(peer, credentials, &input);
        is_incomplete = status == SEC_E_INCOMPLETE_MESSAGE;
        if (!is_incomplete) {
            keep_last(peer, buffers[1].BufferType == SECBUFFER_EXTRA ? buffers[1].cbBuffer : 0);
        }
    }
    if (status == SEC_E_OK) {
        status = QueryContextAttributesW(&peer->context, SECPKG_ATTR_STREAM_SIZES, &peer->sizes);
    }
    return status;
}

static bool write_record(struct peer *peer, const BYTE *data, DWORD size) {
    const DWORD header = peer->sizes.cbHeader;
    const DWORD trailer = peer->sizes.cbTrailer;
    if (header + size + trailer > RECORD_MAX) {
        return false;
    }
    memcpy(peer->record + header, data, size);
    SecBuffer buffers[4] = {
        {header, SECBUFFER_STREAM_HEADER, peer->record},
        {size, SECBUFFER_DATA, peer->record + header},
        {trailer, SECBUFFER_STREAM_TRAILER, peer->record + header + size},
        {0, SECBUFFER_EMPTY, NULL},
    };
    SecBufferDesc message = {SECBUFFER_VERSION, 4, buffers};
    if (EncryptMessage(&peer->context, 0, &message, 0) != SEC_E_OK) {
        return false;
    }
    return send_all(peer->socket, peer->record,
                    buffers[0].cbBuffer + buffers[1].cbBuffer + buffers[2].cbBuffer);
}

static bool write_data(struct peer *peer, const BYTE *data, DWORD size) {
    while (size > 0) {
        const DWORD part = min(size, peer->sizes.cbMaximumMessage);
        if (!write_record(peer, data, part)) {
            return false;
        }
        data += part;
        size -= part;
    }
    return true;
}

// Decrypts the next record into data, which has room for DATA_MAX bytes, and gives its size, 0
// for a record without data. False when the connection ends or a record is wrong.
static bool read_record(struct peer *peer, BYTE *data, DWORD *size) {
    *size = 0;
    SECURITY_STATUS status = SEC_E_INCOMPLETE_MESSAGE;
    SecBuffer buffers[4];
    while (status == SEC_E_INCOMPLETE_MESSAGE) {
        memset(buffers, 0, sizeof buffers);
        buffers[0] = (SecBuffer){peer->used, SECBUFFER_DATA, peer->received};
        SecBufferDesc message = {SECBUFFER_VERSION, 4, buffers};
        if (peer->used > 0) {
            status = DecryptMessage(&peer->context, &message, 0, NULL);
        }
        if (status == SEC_E_INCOMPLETE_MESSAGE && !receive_more(peer)) {
            return false;
        }
    }
    if (status != SEC_E_OK) {
        return false;
    }
    DWORD extra = 0;
    for (size_t i = 0; i < ARRAYSIZE(buffers); i++) {
        if (buffers[i].BufferType == SECBUFFER_DATA && buffers[i].cbBuffer <= DATA_MAX) {
            memcpy(data, buffers[i].pvBuffer, buffers[i].cbBuffer);
            *size = buffers[i].cbBuffer;
        } else if (buffers[i].BufferType == SECBUFFER_EXTRA) {
            extra = buffers[i].cbBuffer;
        }
    }
    keep_last(peer, extra);
    return true;
}

// Says that no more data comes, reads what the other side still sends, and frees everything.
static void close_peer(struct peer *peer) {
    if (peer->has_context) {
        DWORD type = SCHANNEL_SHUTDOWN;
        SecBuffer token = {sizeof type, SECBUFFER_TOKEN, &type};
        SecBufferDesc control = {SECBUFFER_VERSION, 1, &token};
        if (ApplyControlToken(&peer->context, &control) == SEC_E_OK) {
            SecBuffer empty = {0, SECBUFFER_EMPTY, NULL};
            SecBufferDesc input = {SECBUFFER_VERSION, 1, &empty};
            (void)handshake_step(peer, NULL, &input);
        }
        (void)DeleteSecurityContext(&peer->context);
        peer->has_context = false;
    }
    (void)shutdown(peer->socket, SD_SEND);
    char rest[256];
    while (recv(peer->socket, rest, sizeof rest, 0) > 0) {
    }
    (void)closesocket(peer->socket);
}

static void open_peer(struct peer *peer, SOCKET socket, bool is_server) {
    memset(peer, 0, sizeof *peer);
    peer->socket = socket;
    peer->is_server = is_server;
    const DWORD timeout = TIMEOUT_MS;
    (void)setsockopt(socket, SOL_SOCKET, SO_RCVTIMEO, (const char *)&timeout, sizeof timeout);
}

// Whether the client's first message, which is not encrypted, offers the application protocol. The
// server here chooses none, because Wine's cannot on Apple's systems.
static bool offers_protocol(const struct peer *peer) {
    for (DWORD i = 0; i + PROTOCOL_LENGTH <= peer->used; i++) {
        if (memcmp(peer->received + i, PROTOCOL, PROTOCOL_LENGTH) == 0) {
            return true;
        }
    }
    return false;
}

// ---------------------------------------------------------------------------------------------
// The server, one thread for one connection
// ---------------------------------------------------------------------------------------------

// Whether the request is whole: the command and its payload, or the head of an HTTP request.
static bool request_is_whole(const struct service *service) {
    if (service->request_size < COMMAND_LENGTH) {
        return false;
    }
    if (memcmp(service->request, COMMAND, COMMAND_LENGTH) == 0) {
        return service->request_size >= COMMAND_LENGTH + PAYLOAD_SIZE;
    }
    return memcmp(service->request + service->request_size - 4U, "\r\n\r\n", 4U) == 0;
}

static bool read_request(struct service *service) {
    while (!request_is_whole(service)) {
        DWORD size = 0;
        if (service->request_size + DATA_MAX > REQUEST_MAX ||
            !read_record(&service->peer, service->request + service->request_size, &size)) {
            return false;
        }
        service->request_size += size;
    }
    return true;
}

static DWORD WINAPI serve(void *argument) {
    struct service *service = argument;
    fd_set waiting;
    FD_ZERO(&waiting);
    FD_SET(service->listener, &waiting);
    const struct timeval timeout = {TIMEOUT_SECONDS, 0};
    if (select(0, &waiting, NULL, NULL, &timeout) != 1) {
        return 0;
    }
    const SOCKET socket = accept(service->listener, NULL, NULL);
    if (socket == INVALID_SOCKET) {
        return 0;
    }
    open_peer(&service->peer, socket, true);
    // The client's first message comes in one piece over the loopback, and handshake takes what is
    // here already.
    if (receive_more(&service->peer)) {
        service->protocol_offered = offers_protocol(&service->peer);
    }
    service->handshake_done = handshake(&service->peer, service->credentials) == SEC_E_OK;
    if (service->handshake_done && read_request(service)) {
        if (memcmp(service->request, COMMAND, COMMAND_LENGTH) == 0) {
            service->answered =
                write_data(&service->peer, service->request + COMMAND_LENGTH, PAYLOAD_SIZE);
        } else {
            service->answered =
                write_data(&service->peer, (const BYTE *)RESPONSE, sizeof RESPONSE - 1U);
        }
    }
    close_peer(&service->peer);
    return 0;
}

// Starts the server for the next connection.
static HANDLE start_service(SOCKET listener, CredHandle *credentials) {
    memset(&g_service, 0, sizeof g_service);
    g_service.listener = listener;
    g_service.credentials = credentials;
    return CreateThread(NULL, 0, serve, &g_service, 0, NULL);
}

// Waits for the server's thread, after which its results may be read. Every step of the thread
// ends by itself, so the wait needs no bound.
static void end_service(HANDLE thread) {
    (void)WaitForSingleObject(thread, INFINITE);
    (void)CloseHandle(thread);
}

// Listens on a port of the loopback interface that the system picks.
static SOCKET listen_on_loopback(USHORT *port) {
    const SOCKET listener = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
    struct sockaddr_in address = {0};
    int size = sizeof address;
    address.sin_family = AF_INET;
    address.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
    if (listener == INVALID_SOCKET) {
        return INVALID_SOCKET;
    }
    if (bind(listener, (const struct sockaddr *)&address, size) != 0 ||
        listen(listener, SOMAXCONN) != 0 ||
        getsockname(listener, (struct sockaddr *)&address, &size) != 0) {
        (void)closesocket(listener);
        return INVALID_SOCKET;
    }
    *port = ntohs(address.sin_port);
    return listener;
}

static SOCKET connect_to_loopback(USHORT port) {
    const SOCKET client = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
    struct sockaddr_in address = {0};
    address.sin_family = AF_INET;
    address.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
    address.sin_port = htons(port);
    if (client != INVALID_SOCKET &&
        connect(client, (const struct sockaddr *)&address, sizeof address) != 0) {
        (void)closesocket(client);
        return INVALID_SOCKET;
    }
    return client;
}

// ---------------------------------------------------------------------------------------------
// The key and the certificate
// ---------------------------------------------------------------------------------------------

static void delete_identity(struct identity *identity) {
    if (identity->certificate != NULL) {
        (void)CertFreeCertificateContext(identity->certificate);
    }
    if (identity->provider != 0) {
        (void)CryptReleaseContext(identity->provider, 0);
        HCRYPTPROV none = 0;
        (void)CryptAcquireContextW(&none, identity->container, MS_ENH_RSA_AES_PROV_W, PROV_RSA_AES,
                                   CRYPT_DELETEKEYSET);
    }
}

// Makes a key in a container of its own, where Schannel looks for it, and a certificate for
// "localhost" that the key signs itself. delete_identity takes both away again.
static bool make_identity(struct identity *identity) {
    memset(identity, 0, sizeof *identity);
    (void)swprintf(identity->container, CONTAINER_MAX, L"Paneport TLS test %lu",
                   GetCurrentProcessId());
    if (!CryptAcquireContextW(&identity->provider, identity->container, MS_ENH_RSA_AES_PROV_W,
                              PROV_RSA_AES, CRYPT_NEWKEYSET)) {
        return false;
    }
    HCRYPTKEY key = 0;
    if (!CryptGenKey(identity->provider, AT_KEYEXCHANGE, KEY_BITS << 16U, &key)) {
        return false;
    }
    (void)CryptDestroyKey(key);

    BYTE name[64];
    CERT_NAME_BLOB subject = {sizeof name, name};
    if (!CertStrToNameW(X509_ASN_ENCODING, L"CN=" HOST_NAME, CERT_X500_NAME_STR, NULL, name,
                        &subject.cbData, NULL)) {
        return false;
    }
    WCHAR host[] = HOST_NAME;
    CERT_ALT_NAME_ENTRY entry = {.dwAltNameChoice = CERT_ALT_NAME_DNS_NAME, .pwszDNSName = host};
    CERT_ALT_NAME_INFO names = {1, &entry};
    BYTE encoded[64];
    DWORD encoded_size = sizeof encoded;
    if (!CryptEncodeObject(X509_ASN_ENCODING, X509_ALTERNATE_NAME, &names, encoded,
                           &encoded_size)) {
        return false;
    }
    char names_id[] = szOID_SUBJECT_ALT_NAME2;
    char signature_id[] = szOID_RSA_SHA256RSA;
    WCHAR provider_name[] = MS_ENH_RSA_AES_PROV_W;
    CERT_EXTENSION extension = {names_id, FALSE, {encoded_size, encoded}};
    CERT_EXTENSIONS extensions = {1, &extension};
    CRYPT_ALGORITHM_IDENTIFIER signature = {.pszObjId = signature_id};
    CRYPT_KEY_PROV_INFO key_info = {
        .pwszContainerName = identity->container,
        .pwszProvName = provider_name,
        .dwProvType = PROV_RSA_AES,
        .dwKeySpec = AT_KEYEXCHANGE,
    };
    identity->certificate = CertCreateSelfSignCertificate(
        identity->provider, &subject, 0, &key_info, &signature, NULL, NULL, &extensions);
    return identity->certificate != NULL;
}

// Credentials for TLS 1.2, the newest version that every system under test has.
static SECURITY_STATUS acquire_credentials(const CERT_CONTEXT *certificate,
                                           CredHandle *credentials) {
    SCHANNEL_CRED request = {0};
    WCHAR package[] = UNISP_NAME_W;
    TimeStamp expiry;
    request.dwVersion = SCHANNEL_CRED_VERSION;
    if (certificate != NULL) {
        request.cCreds = 1;
        request.paCred = &certificate;
        request.grbitEnabledProtocols = SP_PROT_TLS1_2_SERVER;
    } else {
        request.grbitEnabledProtocols = SP_PROT_TLS1_2_CLIENT;
        request.dwFlags = SCH_CRED_MANUAL_CRED_VALIDATION | SCH_CRED_NO_DEFAULT_CREDS;
    }
    return AcquireCredentialsHandleW(
        NULL, package, certificate != NULL ? SECPKG_CRED_INBOUND : SECPKG_CRED_OUTBOUND, NULL,
        &request, NULL, NULL, credentials, &expiry);
}

// ---------------------------------------------------------------------------------------------
// The checks
// ---------------------------------------------------------------------------------------------

static void report(struct pp_test_run *run, bool passed, const char *what) {
    pp_test_line(run, "tls: %s: %s", what, pp_test_verdict(passed));
    (void)pp_test_check(run, passed, what);
}

// Judges a certificate. engine is NULL for the user's own roots.
static bool chain_errors(HCERTCHAINENGINE engine, const CERT_CONTEXT *certificate, DWORD flags,
                         DWORD *errors) {
    CERT_CHAIN_PARA parameters = {.cbSize = sizeof parameters};
    const CERT_CHAIN_CONTEXT *chain = NULL;
    if (!CertGetCertificateChain(engine, certificate, NULL, NULL, &parameters, flags, NULL,
                                 &chain)) {
        return false;
    }
    *errors = chain->TrustStatus.dwErrorStatus;
    CertFreeCertificateChain(chain);
    return true;
}

static void check_chain(struct pp_test_run *run, const CERT_CONTEXT *certificate) {
    DWORD errors = 0;
    const bool judged = chain_errors(NULL, certificate, 0, &errors);
    report(run, (judged && errors == CERT_TRUST_IS_UNTRUSTED_ROOT) != 0,
           "a certificate that nobody trusts has an untrusted root and no other fault");

    HCERTSTORE roots = CertOpenStore(CERT_STORE_PROV_MEMORY, 0, 0, 0, NULL);
    (void)CertAddCertificateContextToStore(roots, certificate, CERT_STORE_ADD_ALWAYS, NULL);
    CERT_CHAIN_ENGINE_CONFIG config = {.cbSize = sizeof config, .hExclusiveRoot = roots};
    HCERTCHAINENGINE engine = NULL;
    bool accepted = false;
    if (CertCreateCertificateChainEngine(&config, &engine)) {
        accepted = (chain_errors(engine, certificate, 0, &errors) && errors == 0) != 0;
        CertFreeCertificateChainEngine(engine);
    }
    (void)CertCloseStore(roots, 0);
    report(run, accepted, "an engine that has it as a root accepts it");
}

static void check_connection_info(struct pp_test_run *run) {
    SecPkgContext_ConnectionInfo info = {0};
    const SECURITY_STATUS status =
        QueryContextAttributesW(&g_client.context, SECPKG_ATTR_CONNECTION_INFO, &info);
    report(run,
           (status == SEC_E_OK && info.dwProtocol == SP_PROT_TLS1_2_CLIENT &&
            (info.aiCipher == CALG_AES_128 || info.aiCipher == CALG_AES_256) &&
            info.dwCipherStrength >= 128U) != 0,
           "the connection has TLS 1.2 and AES");
}

static void check_shown_certificate(struct pp_test_run *run, const CERT_CONTEXT *certificate) {
    const CERT_CONTEXT *shown = NULL;
    const SECURITY_STATUS status =
        QueryContextAttributesW(&g_client.context, SECPKG_ATTR_REMOTE_CERT_CONTEXT, (void *)&shown);
    bool same = false;
    if (status == SEC_E_OK && shown != NULL) {
        same = (shown->cbCertEncoded == certificate->cbCertEncoded &&
                memcmp(shown->pbCertEncoded, certificate->pbCertEncoded, shown->cbCertEncoded) ==
                    0) != 0;
        (void)CertFreeCertificateContext(shown);
    }
    report(run, same, "the client is shown the server's certificate");
}

static bool exchange_payload(void) {
    memcpy(g_payload, COMMAND, COMMAND_LENGTH);
    for (DWORD i = 0; i < PAYLOAD_SIZE; i++) {
        g_payload[COMMAND_LENGTH + i] = (BYTE)((i * 7U) + (i >> 8U));
    }
    if (!write_data(&g_client, g_payload, sizeof g_payload)) {
        return false;
    }
    DWORD received = 0;
    while (received < PAYLOAD_SIZE) {
        DWORD size = 0;
        if (!read_record(&g_client, g_echo + received, &size)) {
            return false;
        }
        received += size;
    }
    return (received == PAYLOAD_SIZE &&
            memcmp(g_echo, g_payload + COMMAND_LENGTH, PAYLOAD_SIZE) == 0) != 0;
}

static void check_schannel(struct pp_test_run *run, SOCKET listener, USHORT port,
                           CredHandle *server_credentials, const CERT_CONTEXT *certificate) {
    CredHandle credentials;
    if (!pp_test_check(run, acquire_credentials(NULL, &credentials) == SEC_E_OK,
                       "tls: Schannel gives a client no credentials")) {
        return;
    }
    HANDLE thread = start_service(listener, server_credentials);
    const SOCKET socket = connect_to_loopback(port);
    if (pp_test_check(run, socket != INVALID_SOCKET, "tls: no connection to the loopback")) {
        open_peer(&g_client, socket, false);
        const SECURITY_STATUS status = handshake(&g_client, &credentials);
        if (status != SEC_E_OK) {
            pp_test_line(run, "tls: the client's handshake ended with 0x%08lx",
                         (unsigned long)status);
        }
        report(run, status == SEC_E_OK, "Schannel's client and server finish a handshake");
        if (status == SEC_E_OK) {
            check_connection_info(run);
            check_shown_certificate(run, certificate);
            report(run, exchange_payload(), "40000 bytes come back as they were sent");
        }
        close_peer(&g_client);
    }
    end_service(thread);
    (void)FreeCredentialsHandle(&credentials);
}

// What a request through winhttp came to.
struct answer {
    DWORD error; // 0 when the server answered
    DWORD status;
    bool body_is_right;
};

static void read_answer(HINTERNET request, struct answer *answer) {
    DWORD size = sizeof answer->status;
    if (!WinHttpQueryHeaders(request, WINHTTP_QUERY_STATUS_CODE | WINHTTP_QUERY_FLAG_NUMBER,
                             WINHTTP_HEADER_NAME_BY_INDEX, &answer->status, &size,
                             WINHTTP_NO_HEADER_INDEX)) {
        answer->error = GetLastError();
        return;
    }
    char body[BODY_LENGTH + 1U] = {0};
    DWORD received = 0;
    while (received < BODY_LENGTH) {
        DWORD count = 0;
        if (!WinHttpReadData(request, body + received, BODY_LENGTH - received, &count) ||
            count == 0) {
            return;
        }
        received += count;
    }
    answer->body_is_right = memcmp(body, BODY, BODY_LENGTH) == 0;
}

static struct answer ask_with_winhttp(HINTERNET connection, DWORD ignored_faults) {
    struct answer answer = {0};
    HINTERNET request = WinHttpOpenRequest(connection, L"GET", L"/", NULL, WINHTTP_NO_REFERER,
                                           WINHTTP_DEFAULT_ACCEPT_TYPES, WINHTTP_FLAG_SECURE);
    if (request == NULL) {
        answer.error = GetLastError();
        return answer;
    }
    bool set = true;
    if (ignored_faults != 0) {
        set = WinHttpSetOption(request, WINHTTP_OPTION_SECURITY_FLAGS, &ignored_faults,
                               sizeof ignored_faults) != 0;
    }
    if (set &&
        WinHttpSendRequest(request, WINHTTP_NO_ADDITIONAL_HEADERS, 0, WINHTTP_NO_REQUEST_DATA, 0, 0,
                           0) &&
        WinHttpReceiveResponse(request, NULL)) {
        read_answer(request, &answer);
    } else {
        answer.error = GetLastError();
    }
    (void)WinHttpCloseHandle(request);
    return answer;
}

static void check_winhttp(struct pp_test_run *run, SOCKET listener, USHORT port,
                          CredHandle *server_credentials) {
    HINTERNET session = WinHttpOpen(L"Paneport test", WINHTTP_ACCESS_TYPE_NO_PROXY,
                                    WINHTTP_NO_PROXY_NAME, WINHTTP_NO_PROXY_BYPASS, 0);
    HINTERNET connection = session != NULL ? WinHttpConnect(session, HOST_NAME, port, 0) : NULL;
    if (pp_test_check(run, connection != NULL, "tls: winhttp gives no connection")) {
        (void)WinHttpSetTimeouts(session, TIMEOUT_MS, TIMEOUT_MS, TIMEOUT_MS, TIMEOUT_MS);

        HANDLE thread = start_service(listener, server_credentials);
        struct answer answer = ask_with_winhttp(connection, 0);
        end_service(thread);
        // Windows has one error for every fault of a certificate, and Wine another.
        const bool refused = (answer.error == ERROR_WINHTTP_SECURE_FAILURE ||
                              answer.error == ERROR_WINHTTP_SECURE_CHANNEL_ERROR) != 0;
        if (!refused) {
            pp_test_line(run, "tls: winhttp ended with error %lu", answer.error);
        }
        // The server's own handshake ends before the client judges the certificate. So this also
        // says that the refusal is about the certificate and not about TLS.
        report(run, (refused && g_service.handshake_done) != 0,
               "winhttp refuses a server that nobody trusts");
        report(run, g_service.request_size == 0, "it sends that server no request");

        thread = start_service(listener, server_credentials);
        answer = ask_with_winhttp(connection, SECURITY_FLAG_IGNORE_UNKNOWN_CA);
        end_service(thread);
        if (answer.error != 0) {
            pp_test_line(run, "tls: winhttp ended with error %lu", answer.error);
        }
        report(run,
               (answer.error == 0 && answer.status == HTTP_STATUS_OK && answer.body_is_right) != 0,
               "winhttp gets a page over HTTPS from an issuer that the program accepts");
    }
    if (connection != NULL) {
        (void)WinHttpCloseHandle(connection);
    }
    if (session != NULL) {
        (void)WinHttpCloseHandle(session);
    }
}

static void check_loopback(struct pp_test_run *run, const struct identity *identity) {
    CredHandle credentials;
    const SECURITY_STATUS status = acquire_credentials(identity->certificate, &credentials);
    report(run, status == SEC_E_OK, "Schannel takes them as a server's credentials");
    if (status != SEC_E_OK) {
        pp_test_line(run, "tls: AcquireCredentialsHandle ended with 0x%08lx",
                     (unsigned long)status);
        return;
    }
    USHORT port = 0;
    const SOCKET listener = listen_on_loopback(&port);
    if (pp_test_check(run, listener != INVALID_SOCKET, "tls: no port on the loopback")) {
        check_schannel(run, listener, port, &credentials, identity->certificate);
        report(run, g_service.protocol_offered, "the client offers its application protocol");
        report(run, (g_service.handshake_done && g_service.answered) != 0,
               "the server answers the client");
        check_winhttp(run, listener, port, &credentials);
        (void)closesocket(listener);
    }
    (void)FreeCredentialsHandle(&credentials);
}

static void check_own_certificate(struct pp_test_run *run) {
    WSADATA data;
    if (!pp_test_check(run, WSAStartup(MAKEWORD(2, 2), &data) == 0, "tls: no Winsock")) {
        return;
    }
    struct identity identity;
    const bool made = make_identity(&identity);
    if (!made) {
        pp_test_line(run, "tls: the certificate failed with error 0x%08lx", GetLastError());
    }
    report(run, made, "the program makes a key and a certificate");
    if (made) {
        check_chain(run, identity.certificate);
        check_loopback(run, &identity);
    }
    delete_identity(&identity);
    (void)WSACleanup();
}

// Takes the first root that is in order out of the store and returns a copy of it.
static const CERT_CONTEXT *take_root(HCERTSTORE store) {
    const CERT_CONTEXT *root = NULL;
    while ((root = CertEnumCertificatesInStore(store, root)) != NULL) {
        DWORD errors = 0;
        if (chain_errors(NULL, root, 0, &errors) && errors == 0) {
            const CERT_CONTEXT *copy = CertCreateCertificateContext(
                X509_ASN_ENCODING, root->pbCertEncoded, root->cbCertEncoded);
            // The call frees the context of the store, whether it succeeds or not.
            if (!CertDeleteCertificateFromStore(root) && copy != NULL) {
                (void)CertFreeCertificateContext(copy);
                return NULL;
            }
            return copy;
        }
    }
    return NULL;
}

static void check_host_roots(struct pp_test_run *run) {
    // On Windows this would take roots away from the user.
    const HMODULE ntdll = GetModuleHandleW(L"ntdll.dll");
    if (!pp_test_check(run,
                       (ntdll != NULL && GetProcAddress(ntdll, "wine_get_version") != NULL) != 0,
                       "tls: host-roots changes the root store, so it runs only under Wine")) {
        return;
    }
    HCERTSTORE store = CertOpenSystemStoreW(0, L"ROOT");
    if (!pp_test_check(run, store != NULL, "tls: the root store did not open")) {
        return;
    }
    bool refused_without_asking = true;
    bool found = false;
    bool kept = false;
    unsigned tried = 0;
    while (!found && tried < ROOTS_TRIED_MAX) {
        const CERT_CONTEXT *root = take_root(store);
        if (root == NULL) {
            break;
        }
        tried++;
        DWORD errors = 0;
        if (!chain_errors(NULL, root, CERT_CHAIN_DISABLE_AUTH_ROOT_AUTO_UPDATE, &errors) ||
            errors != CERT_TRUST_IS_UNTRUSTED_ROOT) {
            refused_without_asking = false;
        }
        found = (chain_errors(NULL, root, 0, &errors) && errors == 0) != 0;
        kept =
            (kept || (found &&
                      chain_errors(NULL, root, CERT_CHAIN_DISABLE_AUTH_ROOT_AUTO_UPDATE, &errors) &&
                      errors == 0)) != 0;
        (void)CertFreeCertificateContext(root);
    }
    (void)CertCloseStore(store, 0);
    report(run, (tried > 0 && refused_without_asking) != 0,
           "a root that is taken out of the store is not trusted by itself");
    report(run, found, "the system is asked about it and vouches for it");
    report(run, (!kept) != 0, "the answer is not kept for a chain that may not ask");
}

int main(int argc, char **argv) {
    struct pp_test_run run = {"tls", 0U, false};
    pp_test_line(&run, "tls: an %s build", PP_TEST_ARCHITECTURE);
    if (argc == 1) {
        check_own_certificate(&run);
    } else if (argc == 2 && strcmp(argv[1], "host-roots") == 0) {
        check_host_roots(&run);
    } else {
        (void)pp_test_check(&run, false, "tls: the only argument is host-roots");
    }
    return pp_test_finish(&run, 0);
}
