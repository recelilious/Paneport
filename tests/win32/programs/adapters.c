// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// adapters.exe: the lists of network adapters, addresses, routes and sockets that a game asks for
// as it starts (stage L6). It asks iphlpapi for them in the ways that games use and checks that the
// answers describe the same adapters, and the sockets that it opened itself. It names no address,
// adapter or index, only whether the answers agree, and it sends nothing: a route is looked up
// without a packet. It needs a network, because it looks for an adapter that is up.

#include <stdbool.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

// winsock2.h has to come before windows.h, and iphlpapi.h needs both.
#include <winsock2.h>
#include <ws2tcpip.h>

#include <windows.h>

#include <iphlpapi.h>

#include "test_output.h"

// How often a list is asked for again because it grew between two calls.
#define ATTEMPTS 5U

// The loopback's address, and one of the block that RFC 5737 keeps for documentation, which no
// network has. Both are in network order, as iphlpapi takes them.
#define LOOPBACK_ADDRESS 0x0100007FU
#define OUTSIDE_ADDRESS 0x010200C0U

// What GetAdaptersAddresses says of the loopback and of the first other adapter that is up and has
// an IPv4 address. The rest of the program looks for the same two in the other lists.
struct adapters {
    IP_ADAPTER_ADDRESSES *list;
    DWORD loopback;
    DWORD index;
    DWORD type;
    DWORD address;
};

// The two ways of iphlpapi to say that a buffer is too small.
static bool grew(DWORD error) {
    return (error == ERROR_BUFFER_OVERFLOW || error == ERROR_INSUFFICIENT_BUFFER) != 0;
}

// The adapters with their addresses of one family, or of both with AF_UNSPEC, or NULL. The caller
// frees the list.
static IP_ADAPTER_ADDRESSES *addresses_of(struct pp_test_run *run, ULONG family) {
    IP_ADAPTER_ADDRESSES *list = NULL;
    ULONG size = 0;
    DWORD error = ERROR_BUFFER_OVERFLOW;
    for (unsigned attempt = 0; attempt < ATTEMPTS && grew(error); attempt++) {
        free(list);
        list = size == 0 ? NULL : malloc(size);
        error = GetAdaptersAddresses(family, GAA_FLAG_INCLUDE_PREFIX | GAA_FLAG_INCLUDE_GATEWAYS,
                                     NULL, list, &size);
    }
    if (error != ERROR_SUCCESS || list == NULL) {
        pp_test_line(run, "adapters: GetAdaptersAddresses gave error %lu", error);
        free(list);
        return NULL;
    }
    return list;
}

// The first IPv4 address of an adapter, or 0.
static DWORD ipv4_address(const IP_ADAPTER_ADDRESSES *adapter) {
    for (const IP_ADAPTER_UNICAST_ADDRESS *entry = adapter->FirstUnicastAddress; entry != NULL;
         entry = entry->Next) {
        if (entry->Address.lpSockaddr->sa_family == AF_INET) {
            struct sockaddr_in address;
            memcpy(&address, entry->Address.lpSockaddr, sizeof address);
            return address.sin_addr.s_addr;
        }
    }
    return 0;
}

// Finds the two adapters that the other checks follow, and checks that both are there.
static bool find_adapters(struct pp_test_run *run, struct adapters *found) {
    found->list = addresses_of(run, AF_UNSPEC);
    for (const IP_ADAPTER_ADDRESSES *adapter = found->list; adapter != NULL;
         adapter = adapter->Next) {
        if (adapter->OperStatus != IfOperStatusUp || ipv4_address(adapter) == 0) {
            continue;
        }
        if (adapter->IfType == IF_TYPE_SOFTWARE_LOOPBACK) {
            if (ipv4_address(adapter) == LOOPBACK_ADDRESS) {
                found->loopback = adapter->IfIndex;
            }
        } else if (found->index == 0) {
            found->index = adapter->IfIndex;
            found->type = adapter->IfType;
            found->address = ipv4_address(adapter);
        }
    }
    const bool passed = (found->loopback != 0 && found->index != 0) != 0;
    pp_test_line(run, "adapters: the loopback and an adapter that is up have addresses: %s",
                 pp_test_verdict(passed));
    return pp_test_check(run, passed, "adapters: GetAdaptersAddresses");
}

// Whether the loopback has its IPv6 address too, and no gateway, which would make a game take it
// for the way out.
static void check_loopback(struct pp_test_run *run, const struct adapters *found) {
    static const struct in6_addr k_loopback = IN6ADDR_LOOPBACK_INIT;
    bool ipv6 = false;
    bool no_gateway = true;
    for (const IP_ADAPTER_ADDRESSES *adapter = found->list; adapter != NULL;
         adapter = adapter->Next) {
        if (adapter->IfIndex != found->loopback) {
            continue;
        }
        no_gateway = adapter->FirstGatewayAddress == NULL;
        for (const IP_ADAPTER_UNICAST_ADDRESS *entry = adapter->FirstUnicastAddress; entry != NULL;
             entry = entry->Next) {
            if (entry->Address.lpSockaddr->sa_family == AF_INET6) {
                struct sockaddr_in6 address;
                memcpy(&address, entry->Address.lpSockaddr, sizeof address);
                if (memcmp(&address.sin6_addr, &k_loopback, sizeof k_loopback) == 0) {
                    ipv6 = true;
                }
            }
        }
    }
    pp_test_line(run, "adapters: the loopback has an IPv6 address and no gateway: %s",
                 pp_test_verdict((ipv6 && no_gateway) != 0));
    (void)pp_test_check(run, ipv6, "adapters: the loopback's IPv6 address");
    (void)pp_test_check(run, no_gateway, "adapters: the loopback's gateway");
}

// Whether the table of the interfaces of one family has the loopback.
static bool has_loopback_interface(const struct adapters *found, ADDRESS_FAMILY family) {
    MIB_IPINTERFACE_TABLE *table = NULL;
    if (GetIpInterfaceTable(family, &table) != NO_ERROR) {
        return false;
    }
    bool has = false;
    for (ULONG row = 0; row < table->NumEntries; row++) {
        if (table->Table[row].Family == family &&
            table->Table[row].InterfaceIndex == found->loopback) {
            has = true;
        }
    }
    FreeMibTable(table);
    return has;
}

static void check_ip_interfaces(struct pp_test_run *run, const struct adapters *found) {
    const bool ipv4 = has_loopback_interface(found, AF_INET);
    const bool ipv6 = has_loopback_interface(found, AF_INET6);
    pp_test_line(run, "adapters: both tables of IP interfaces have the loopback: %s",
                 pp_test_verdict((ipv4 && ipv6) != 0));
    (void)pp_test_check(run, ipv4, "adapters: GetIpInterfaceTable for IPv4");
    (void)pp_test_check(run, ipv6, "adapters: GetIpInterfaceTable for IPv6");
}

// Whether the full list has an adapter of this name.
static bool is_listed(const struct adapters *found, const char *name) {
    for (const IP_ADAPTER_ADDRESSES *adapter = found->list; adapter != NULL;
         adapter = adapter->Next) {
        if (strcmp(adapter->AdapterName, name) == 0) {
            return true;
        }
    }
    return false;
}

// Whether a list of one family holds addresses of that family alone, on adapters of the full list.
static bool family_agrees(struct pp_test_run *run, const struct adapters *found, ULONG family) {
    IP_ADAPTER_ADDRESSES *list = addresses_of(run, family);
    bool agrees = list != NULL;
    for (const IP_ADAPTER_ADDRESSES *adapter = list; adapter != NULL; adapter = adapter->Next) {
        agrees = (agrees && is_listed(found, adapter->AdapterName)) != 0;
        for (const IP_ADAPTER_UNICAST_ADDRESS *entry = adapter->FirstUnicastAddress; entry != NULL;
             entry = entry->Next) {
            agrees = (agrees && entry->Address.lpSockaddr->sa_family == family) != 0;
        }
    }
    free(list);
    return agrees;
}

static void check_families(struct pp_test_run *run, const struct adapters *found) {
    const bool ipv4 = family_agrees(run, found, AF_INET);
    const bool ipv6 = family_agrees(run, found, AF_INET6);
    pp_test_line(run, "adapters: a list of one family holds only its addresses: %s",
                 pp_test_verdict((ipv4 && ipv6) != 0));
    (void)pp_test_check(run, ipv4, "adapters: the IPv4 addresses");
    (void)pp_test_check(run, ipv6, "adapters: the IPv6 addresses");
}

// Whether GetAdaptersInfo, the older call, has the adapter with the same index, type and address.
static void check_adapters_info(struct pp_test_run *run, const struct adapters *found) {
    IP_ADAPTER_INFO *list = NULL;
    ULONG size = 0;
    DWORD error = ERROR_BUFFER_OVERFLOW;
    for (unsigned attempt = 0; attempt < ATTEMPTS && grew(error); attempt++) {
        free(list);
        list = size == 0 ? NULL : malloc(size);
        error = GetAdaptersInfo(list, &size);
    }
    BYTE bytes[4];
    memcpy(bytes, &found->address, sizeof bytes);
    char expected[16];
    (void)snprintf(expected, sizeof expected, "%u.%u.%u.%u", bytes[0], bytes[1], bytes[2],
                   bytes[3]);
    bool same = false;
    for (const IP_ADAPTER_INFO *adapter = error == ERROR_SUCCESS ? list : NULL; adapter != NULL;
         adapter = adapter->Next) {
        for (const IP_ADDR_STRING *entry = &adapter->IpAddressList; entry != NULL;
             entry = entry->Next) {
            if (adapter->Index == found->index && adapter->Type == found->type &&
                strcmp(entry->IpAddress.String, expected) == 0) {
                same = true;
            }
        }
    }
    free(list);
    pp_test_line(run, "adapters: GetAdaptersInfo has the same adapter, error %lu: %s", error,
                 pp_test_verdict(same));
    (void)pp_test_check(run, same, "adapters: GetAdaptersInfo");
}

// Whether GetIfTable has the loopback and the adapter under the same indexes.
static void check_interface_table(struct pp_test_run *run, const struct adapters *found) {
    MIB_IFTABLE *table = NULL;
    ULONG size = 0;
    DWORD error = ERROR_INSUFFICIENT_BUFFER;
    for (unsigned attempt = 0; attempt < ATTEMPTS && grew(error); attempt++) {
        free(table);
        table = size == 0 ? NULL : malloc(size);
        error = GetIfTable(table, &size, TRUE);
    }
    bool loopback = false;
    bool adapter = false;
    const DWORD count = error == ERROR_SUCCESS && table != NULL ? table->dwNumEntries : 0;
    for (DWORD row = 0; row < count; row++) {
        const MIB_IFROW *entry = &table->table[row];
        if (entry->dwIndex == found->loopback && entry->dwType == IF_TYPE_SOFTWARE_LOOPBACK) {
            loopback = true;
        }
        if (entry->dwIndex == found->index && entry->dwType == found->type) {
            adapter = true;
        }
    }
    free(table);
    pp_test_line(run, "adapters: GetIfTable has the same two, error %lu: %s", error,
                 pp_test_verdict((loopback && adapter) != 0));
    (void)pp_test_check(run, loopback, "adapters: the loopback in GetIfTable");
    (void)pp_test_check(run, adapter, "adapters: the adapter in GetIfTable");
}

// Whether GetIpAddrTable gives both addresses to the adapters that have them.
static void check_address_table(struct pp_test_run *run, const struct adapters *found) {
    MIB_IPADDRTABLE *table = NULL;
    ULONG size = 0;
    DWORD error = ERROR_INSUFFICIENT_BUFFER;
    for (unsigned attempt = 0; attempt < ATTEMPTS && grew(error); attempt++) {
        free(table);
        table = size == 0 ? NULL : malloc(size);
        error = GetIpAddrTable(table, &size, TRUE);
    }
    bool loopback = false;
    bool adapter = false;
    const DWORD count = error == ERROR_SUCCESS && table != NULL ? table->dwNumEntries : 0;
    for (DWORD row = 0; row < count; row++) {
        const MIB_IPADDRROW *entry = &table->table[row];
        if (entry->dwAddr == LOOPBACK_ADDRESS && entry->dwIndex == found->loopback) {
            loopback = true;
        }
        if (entry->dwAddr == found->address && entry->dwIndex == found->index) {
            adapter = true;
        }
    }
    free(table);
    pp_test_line(run, "adapters: GetIpAddrTable has their addresses, error %lu: %s", error,
                 pp_test_verdict((loopback && adapter) != 0));
    (void)pp_test_check(run, loopback, "adapters: the loopback in GetIpAddrTable");
    (void)pp_test_check(run, adapter, "adapters: the adapter in GetIpAddrTable");
}

// Whether the adapter of this index is up.
static bool is_up(const struct adapters *found, DWORD index) {
    for (const IP_ADAPTER_ADDRESSES *adapter = found->list; adapter != NULL;
         adapter = adapter->Next) {
        if (adapter->IfIndex == index) {
            return adapter->OperStatus == IfOperStatusUp;
        }
    }
    return false;
}

// Whether the loopback's address goes to the loopback, and an outside address to an adapter that
// is up, which both calls name alike.
static void check_best_interface(struct pp_test_run *run, const struct adapters *found) {
    DWORD index = 0;
    DWORD error = GetBestInterface(LOOPBACK_ADDRESS, &index);
    const bool loopback = (error == ERROR_SUCCESS && index == found->loopback) != 0;
    pp_test_line(run, "adapters: the loopback's address is on the loopback, error %lu: %s", error,
                 pp_test_verdict(loopback));
    (void)pp_test_check(run, loopback, "adapters: GetBestInterface for the loopback");

    struct sockaddr_in outside = {.sin_family = AF_INET};
    outside.sin_addr.s_addr = OUTSIDE_ADDRESS;
    DWORD other_index = 0;
    index = 0;
    error = GetBestInterface(OUTSIDE_ADDRESS, &index);
    const DWORD other_error = GetBestInterfaceEx((struct sockaddr *)(void *)&outside, &other_index);
    const bool adapter = (error == ERROR_SUCCESS && other_error == ERROR_SUCCESS &&
                          index == other_index && index != found->loopback) != 0;
    const bool up = is_up(found, index);
    pp_test_line(run, "adapters: an outside address is on an adapter that is up, error %lu: %s",
                 error, pp_test_verdict((adapter && up) != 0));
    (void)pp_test_check(run, adapter, "adapters: GetBestInterface for an outside address");
    (void)pp_test_check(run, up, "adapters: the adapter for an outside address is up");
}

// Opens a socket of this type on a free port of the loopback, and gives the port in network order.
static SOCKET open_socket(int type, DWORD *port) {
    struct sockaddr_in address = {.sin_family = AF_INET};
    address.sin_addr.s_addr = LOOPBACK_ADDRESS;
    int size = (int)sizeof address;
    const SOCKET opened = socket(AF_INET, type, 0);
    if (opened == INVALID_SOCKET) {
        return INVALID_SOCKET;
    }
    if (bind(opened, (struct sockaddr *)(void *)&address, size) != 0 ||
        (type == SOCK_STREAM && listen(opened, 1) != 0) ||
        getsockname(opened, (struct sockaddr *)(void *)&address, &size) != 0) {
        (void)closesocket(opened);
        return INVALID_SOCKET;
    }
    *port = address.sin_port;
    return opened;
}

// Whether the table of the listening TCP sockets has this program's, on this port.
static bool tcp_table_has(DWORD port, DWORD *error) {
    MIB_TCPTABLE_OWNER_PID *table = NULL;
    DWORD size = 0;
    *error = ERROR_INSUFFICIENT_BUFFER;
    for (unsigned attempt = 0; attempt < ATTEMPTS && grew(*error); attempt++) {
        free(table);
        table = size == 0 ? NULL : malloc(size);
        *error = GetExtendedTcpTable(table, &size, FALSE, AF_INET, TCP_TABLE_OWNER_PID_LISTENER, 0);
    }
    bool has = false;
    const DWORD count = *error == ERROR_SUCCESS && table != NULL ? table->dwNumEntries : 0;
    for (DWORD row = 0; row < count; row++) {
        const MIB_TCPROW_OWNER_PID *entry = &table->table[row];
        if (entry->dwLocalAddr == LOOPBACK_ADDRESS && entry->dwLocalPort == port &&
            entry->dwOwningPid == GetCurrentProcessId()) {
            has = true;
        }
    }
    free(table);
    return has;
}

// Whether the table of the UDP sockets has this program's, on this port.
static bool udp_table_has(DWORD port, DWORD *error) {
    MIB_UDPTABLE_OWNER_PID *table = NULL;
    DWORD size = 0;
    *error = ERROR_INSUFFICIENT_BUFFER;
    for (unsigned attempt = 0; attempt < ATTEMPTS && grew(*error); attempt++) {
        free(table);
        table = size == 0 ? NULL : malloc(size);
        *error = GetExtendedUdpTable(table, &size, FALSE, AF_INET, UDP_TABLE_OWNER_PID, 0);
    }
    bool has = false;
    const DWORD count = *error == ERROR_SUCCESS && table != NULL ? table->dwNumEntries : 0;
    for (DWORD row = 0; row < count; row++) {
        const MIB_UDPROW_OWNER_PID *entry = &table->table[row];
        if (entry->dwLocalAddr == LOOPBACK_ADDRESS && entry->dwLocalPort == port &&
            entry->dwOwningPid == GetCurrentProcessId()) {
            has = true;
        }
    }
    free(table);
    return has;
}

// Whether the tables of the sockets have the two that this program opens on the loopback.
static void check_sockets(struct pp_test_run *run) {
    WSADATA data;
    if (!pp_test_check(run, WSAStartup(MAKEWORD(2, 2), &data) == 0, "adapters: WSAStartup")) {
        return;
    }
    DWORD tcp_port = 0;
    DWORD udp_port = 0;
    const SOCKET tcp = open_socket(SOCK_STREAM, &tcp_port);
    const SOCKET udp = open_socket(SOCK_DGRAM, &udp_port);
    if (pp_test_check(run, (tcp != INVALID_SOCKET && udp != INVALID_SOCKET) != 0,
                      "adapters: the two sockets")) {
        DWORD error = ERROR_SUCCESS;
        const bool has_tcp = tcp_table_has(tcp_port, &error);
        pp_test_line(run, "adapters: the TCP table has this program's socket, error %lu: %s", error,
                     pp_test_verdict(has_tcp));
        (void)pp_test_check(run, has_tcp, "adapters: GetExtendedTcpTable");
        const bool has_udp = udp_table_has(udp_port, &error);
        pp_test_line(run, "adapters: the UDP table has this program's socket, error %lu: %s", error,
                     pp_test_verdict(has_udp));
        (void)pp_test_check(run, has_udp, "adapters: GetExtendedUdpTable");
    }
    if (tcp != INVALID_SOCKET) {
        (void)closesocket(tcp);
    }
    if (udp != INVALID_SOCKET) {
        (void)closesocket(udp);
    }
    (void)WSACleanup();
}

// Whether the table of the neighbours answers. It may be empty, and iOS may refuse it.
static void check_neighbours(struct pp_test_run *run) {
    MIB_IPNETTABLE *table = NULL;
    ULONG size = 0;
    DWORD error = ERROR_INSUFFICIENT_BUFFER;
    for (unsigned attempt = 0; attempt < ATTEMPTS && grew(error); attempt++) {
        free(table);
        table = size == 0 ? NULL : malloc(size);
        error = GetIpNetTable(table, &size, FALSE);
    }
    free(table);
    const bool answered = (error == ERROR_SUCCESS || error == ERROR_NO_DATA) != 0;
    pp_test_line(run, "adapters: the table of the neighbours answers: %s",
                 pp_test_verdict(answered));
    (void)pp_test_check(run, answered, "adapters: GetIpNetTable");
}

// Whether a request for news of the addresses comes back at once. Whether it is taken depends on
// the mode: Paneport's single-process mode refuses it.
static void check_notification(struct pp_test_run *run) {
    HANDLE handle = NULL;
    OVERLAPPED request;
    memset(&request, 0, sizeof request);
    request.hEvent = CreateEventW(NULL, TRUE, FALSE, NULL);
    const DWORD error = NotifyAddrChange(&handle, &request);
    bool ended = error != ERROR_SUCCESS;
    if (error == ERROR_IO_PENDING) {
        ended = (CancelIPChangeNotify(&request) != 0 &&
                 WaitForSingleObject(request.hEvent, 10000) == WAIT_OBJECT_0) != 0;
    }
    if (request.hEvent != NULL) {
        (void)CloseHandle(request.hEvent);
    }
    pp_test_line(run, "adapters: a request for news of the addresses does not wait: %s",
                 pp_test_verdict(ended));
    (void)pp_test_check(run, ended, "adapters: NotifyAddrChange");
}

int main(void) {
    struct pp_test_run run = {"adapters", 0U, false};
    pp_test_line(&run, "adapters: an %s build", PP_TEST_ARCHITECTURE);
    struct adapters found = {NULL, 0, 0, 0, 0};
    if (find_adapters(&run, &found)) {
        check_loopback(&run, &found);
        check_ip_interfaces(&run, &found);
        check_families(&run, &found);
        check_adapters_info(&run, &found);
        check_interface_table(&run, &found);
        check_address_table(&run, &found);
        check_best_interface(&run, &found);
    }
    check_sockets(&run);
    check_neighbours(&run);
    check_notification(&run);
    free(found.list);
    return pp_test_finish(&run, 0);
}
