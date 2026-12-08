// 3DS Discord Presence - Luma3DS plugin
// Runs inside the game process and sends a small UDP heartbeat to the PC helper.

#include <3ds.h>
#include <arpa/inet.h>
#include <malloc.h>
#include <netinet/in.h>
#include <stdbool.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/socket.h>
#include <unistd.h>

#include "plgldr.h"

#define CONFIG_PATH "sdmc:/3ds/discord-presence/config.txt"
#define DEFAULT_PORT 5005
#define HEARTBEAT_MS 5000ULL
#define RETRY_MS 15000ULL
#define SOC_BUFFERSIZE (1024 * 1024)
#define SOC_ALIGN 0x1000

// libctru needs these symbols in a plugin build (normally provided by the
// 3dsx startup code).
void *__service_ptr = NULL;
u32 __apt_appid = 0;
u32 __system_runflags = 0;
u32 __tdata_align = 8;
Result __sync_init(void);
void __system_initSyscalls(void);

extern char *fake_heap_start;
extern char *fake_heap_end;
extern u32 __ctru_heap;
extern u32 __ctru_linear_heap;
u32 __ctru_heap_size = 0;
u32 __ctru_linear_heap_size = 0;

static u8 *sSocBuffer = NULL;
static int sSock = -1;
static struct sockaddr_in sRemote;
static u64 sTitleId = 0;
static u64 sLastSend = 0;
static char sIp[32] = {0};
static u16 sPort = DEFAULT_PORT;
static bool sBroadcast = true;

static void AllocateHeaps(PluginHeader *header)
{
    u32 heapSize = header->heapSize;

    if (heapSize == 0)
        heapSize = 2 * 1024 * 1024;

    __ctru_heap_size = heapSize;
    __ctru_linear_heap_size = 0;

    fake_heap_start = (char *)header->heapVA;
    fake_heap_end = fake_heap_start + heapSize;
    __ctru_heap = header->heapVA;
    __ctru_linear_heap = 0;
}

static void GetCurrentTitleId(void)
{
    s64 programId = 0;
    Result res = svcGetProcessInfo(&programId, CUR_PROCESS_HANDLE, 0x10001);
    if (R_FAILED(res) || programId == 0)
    {
        res = svcGetProcessInfo(&programId, CUR_PROCESS_HANDLE, 0x10000);
    }
    if (R_SUCCEEDED(res) && programId != 0)
    {
        sTitleId = (u64)programId;
    }
    else
    {
        sTitleId = 0;
    }
}

static char *Trim(char *s)
{
    while (*s == ' ' || *s == '\t') s++;
    char *end = s + strlen(s);
    while (end > s && (end[-1] == '\r' || end[-1] == '\n' || end[-1] == ' ' || end[-1] == '\t'))
    {
        *--end = 0;
    }
    return s;
}

static void LoadConfig(void)
{
    sIp[0] = 0;
    sPort = DEFAULT_PORT;
    sBroadcast = true;

    FILE *f = fopen(CONFIG_PATH, "r");
    if (!f)
        return;

    char line[128];
    while (fgets(line, sizeof(line), f))
    {
        char *p = Trim(line);
        if (*p == 0 || *p == '#' || *p == ';')
            continue;

        if (strncmp(p, "ip=", 3) == 0)
        {
            char *value = Trim(p + 3);
            if (*value)
            {
                strncpy(sIp, value, sizeof(sIp) - 1);
                sIp[sizeof(sIp) - 1] = 0;
            }
        }
        else if (strncmp(p, "port=", 5) == 0)
        {
            long port = strtol(p + 5, NULL, 10);
            if (port > 0 && port <= 65535)
                sPort = (u16)port;
        }
    }
    fclose(f);

    if (sIp[0] != 0 && strcmp(sIp, "auto") != 0 && strcmp(sIp, "broadcast") != 0)
    {
        struct in_addr addr;
        if (inet_aton(sIp, &addr) != 0)
        {
            sBroadcast = false;
        }
        else
        {
            sIp[0] = 0;
            sBroadcast = true;
        }
    }
    else
    {
        sIp[0] = 0;
        sBroadcast = true;
    }
}

static bool OpenSocket(void)
{
    if (!sSocBuffer)
    {
        sSocBuffer = (u8 *)memalign(SOC_ALIGN, SOC_BUFFERSIZE);
        if (!sSocBuffer)
            return false;
    }

    if (R_FAILED(socInit((u32 *)sSocBuffer, SOC_BUFFERSIZE)))
        return false;

    int sock = socket(AF_INET, SOCK_DGRAM, 0);
    if (sock < 0)
    {
        socExit();
        return false;
    }

    memset(&sRemote, 0, sizeof(sRemote));
    sRemote.sin_family = AF_INET;
    sRemote.sin_port = htons(sPort);

    if (sBroadcast)
    {
        sRemote.sin_addr.s_addr = htonl(INADDR_BROADCAST);
        int yes = 1;
        setsockopt(sock, SOL_SOCKET, SO_BROADCAST, &yes, sizeof(yes));
    }
    else
    {
        inet_aton(sIp, &sRemote.sin_addr);
    }

    sSock = sock;
    return true;
}

static void CloseSocket(void)
{
    if (sSock >= 0)
    {
        close(sSock);
        sSock = -1;
    }
    socExit();
}

static bool SendPacket(const char *type)
{
    if (sSock < 0)
        return false;

    char payload[192];
    int len = snprintf(payload, sizeof(payload),
                       "{\"v\":1,\"t\":\"%s\",\"id\":\"%016llX\"}",
                       type, (unsigned long long)sTitleId);
    if (len <= 0 || len >= (int)sizeof(payload))
        return false;

    int sent = (int)sendto(sSock, payload, (size_t)len, 0,
                           (struct sockaddr *)&sRemote, sizeof(sRemote));
    return sent == len;
}

static void PresenceThread(void *arg)
{
    (void)arg;

    if (R_FAILED(fsInit()))
    {
        // Without fs the plugin can still use UDP broadcast.
    }
    LoadConfig();

    u64 nextRetry = 0;
    bool started = false;

    for (;;)
    {
        u64 now = osGetTime();

        if (sSock < 0)
        {
            if (now < nextRetry)
            {
                svcSleepThread(1000000000ULL);
                continue;
            }
            if (!OpenSocket())
            {
                nextRetry = now + RETRY_MS;
                svcSleepThread(1000000000ULL);
                continue;
            }
            started = false;
        }

        if (!started)
        {
            if (SendPacket("start"))
            {
                started = true;
                sLastSend = now;
            }
            else
            {
                CloseSocket();
                nextRetry = now + RETRY_MS;
                continue;
            }
        }
        else if (now - sLastSend >= HEARTBEAT_MS)
        {
            if (SendPacket("hb"))
            {
                sLastSend = now;
            }
            else
            {
                CloseSocket();
                nextRetry = now + RETRY_MS;
                continue;
            }
        }

        svcSleepThread(1000000000ULL);
    }
}

void main(void)
{
    PluginHeader *header = (PluginHeader *)0x07000000;
    if (header->magic != HeaderMagic)
        return;

    AllocateHeaps(header);
    __sync_init();
    __system_initSyscalls();

    srvInit();
    GetCurrentTitleId();
    plgLdrInit();

    threadCreate(PresenceThread, NULL, 0x8000, 0x30, -2, true);
}
