// 3DS Discord Presence - installer / configurator CIA

#include <3ds.h>
#include <arpa/inet.h>
#include <stdarg.h>
#include <stdbool.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>
#include <unistd.h>

#define PLUGIN_PATH "sdmc:/luma/plugins/default.3gx"
#define PLUGIN_ALT_PATH "sdmc:/luma/plugins/default/default.3gx"
#define PLUGIN_BACKUP "sdmc:/luma/plugins/default.3gx.bak"
#define CONFIG_DIR "sdmc:/3ds/discord-presence"
#define CONFIG_PATH "sdmc:/3ds/discord-presence/config.txt"

extern const u8 default_3gx[];
extern const u8 default_3gx_end[];

static PrintConsole sTop;
static PrintConsole sBottom;
static char sIp[64] = "auto";
static u16 sPort = 5005;
static char sStatus[160] = "Pronto.";

static bool FileExists(const char *path)
{
    struct stat st;
    return stat(path, &st) == 0;
}

static void EnsureDirs(void)
{
    mkdir("sdmc:/luma", 0777);
    mkdir("sdmc:/luma/plugins", 0777);
    mkdir("sdmc:/luma/plugins/default", 0777);
    mkdir("sdmc:/3ds", 0777);
    mkdir(CONFIG_DIR, 0777);
}

static bool WriteAll(const char *path, const void *data, size_t size)
{
    FILE *f = fopen(path, "wb");
    if (!f)
        return false;

    size_t written = fwrite(data, 1, size, f);
    int closed = fclose(f);
    if (written != size || closed != 0)
    {
        remove(path);
        return false;
    }

    struct stat st;
    return stat(path, &st) == 0 && (size_t)st.st_size == size;
}

static bool CopyFile(const char *src, const char *dst)
{
    FILE *in = fopen(src, "rb");
    if (!in)
        return false;

    FILE *out = fopen(dst, "wb");
    if (!out)
    {
        fclose(in);
        return false;
    }

    char buffer[4096];
    bool ok = true;
    size_t readBytes;
    while ((readBytes = fread(buffer, 1, sizeof(buffer), in)) > 0)
    {
        if (fwrite(buffer, 1, readBytes, out) != readBytes)
        {
            ok = false;
            break;
        }
    }
    if (ferror(in))
        ok = false;

    if (fclose(out) != 0)
        ok = false;
    fclose(in);

    if (!ok)
        remove(dst);
    return ok;
}

static bool InstallPlugin(void)
{
    EnsureDirs();

    // Keep a one-time backup of a pre-existing default plugin so uninstalling
    // this CIA does not destroy another plugin the user already had.
    if (FileExists(PLUGIN_PATH) && !FileExists(PLUGIN_BACKUP))
        CopyFile(PLUGIN_PATH, PLUGIN_BACKUP);

    size_t pluginSize = (size_t)(default_3gx_end - default_3gx);
    bool primary = WriteAll(PLUGIN_PATH, default_3gx, pluginSize);
    WriteAll(PLUGIN_ALT_PATH, default_3gx, pluginSize);
    return primary;
}

static void RemovePlugin(void)
{
    remove(PLUGIN_PATH);
    remove(PLUGIN_ALT_PATH);

    if (FileExists(PLUGIN_BACKUP))
    {
        if (rename(PLUGIN_BACKUP, PLUGIN_PATH) != 0)
            CopyFile(PLUGIN_BACKUP, PLUGIN_PATH);
        remove(PLUGIN_BACKUP);
    }
}

static char *Trim(char *s)
{
    while (*s == ' ' || *s == '\t') s++;
    char *end = s + strlen(s);
    while (end > s && (end[-1] == '\r' || end[-1] == '\n' || end[-1] == ' ' || end[-1] == '\t'))
        *--end = 0;
    return s;
}

static void ReadConfig(void)
{
    strcpy(sIp, "auto");
    sPort = 5005;

    FILE *f = fopen(CONFIG_PATH, "r");
    if (!f)
        return;

    char line[128];
    while (fgets(line, sizeof(line), f))
    {
        char *p = Trim(line);
        if (strncmp(p, "ip=", 3) == 0)
        {
            char *v = Trim(p + 3);
            if (*v)
            {
                strncpy(sIp, v, sizeof(sIp) - 1);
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
}

static bool SaveConfig(const char *ip)
{
    EnsureDirs();

    FILE *f = fopen(CONFIG_PATH, "w");
    if (!f)
        return false;

    int ok = fprintf(f, "ip=%s\nport=%u\n", ip, (unsigned)sPort);
    int closed = fclose(f);
    return ok > 0 && closed == 0;
}

static void SetStatus(const char *fmt, ...)
{
    va_list args;
    va_start(args, fmt);
    vsnprintf(sStatus, sizeof(sStatus), fmt, args);
    va_end(args);
}

static void DrawUI(void)
{
    bool installed = FileExists(PLUGIN_PATH);
    const char *ipText = (strcmp(sIp, "auto") == 0) ? "Broadcast (auto)" : sIp;

    consoleSelect(&sTop);
    consoleClear();
    printf("\n");
    printf("   3DS DISCORD PRESENCE\n");
    printf("  ==========================================\n\n");
    printf("  Plugin Luma:  %s\n", installed ? "INSTALLATO" : "NON INSTALLATO");
    printf("  IP del PC:    %s\n", ipText);
    printf("  Porta UDP:    %u\n\n", (unsigned)sPort);
    printf("  ------------------------------------------\n");
    printf("  %s\n", sStatus);
    printf("  ------------------------------------------\n");

    consoleSelect(&sBottom);
    consoleClear();
    printf("  COME FUNZIONA\n\n");
    printf("  1. Installa il plugin (A).\n");
    printf("  2. Configura l'IP del PC (X).\n");
    printf("  3. Riavvia la console.\n");
    printf("  4. Apri Discord sul PC.\n");
    printf("  5. Avvia un gioco.\n\n");
    printf("  A Installa   X IP   Y Rimuovi   B Esci\n\n");
    printf("  Richiede Luma3DS con Plugin Loader\n");
    printf("  attivo (Rosalina: L+Down+Select).\n");

    consoleSelect(&sTop);
}

static bool AskIp(void)
{
    SwkbdState swkbd;
    char buf[64] = {0};

    swkbdInit(&swkbd, SWKBD_TYPE_NORMAL, 2, 15);
    swkbdSetHintText(&swkbd, "IP del PC (es. 192.168.1.50)");
    if (strcmp(sIp, "auto") != 0)
        swkbdSetInitialText(&swkbd, sIp);
    swkbdSetValidation(&swkbd, SWKBD_NOTEMPTY_NOTBLANK, 0, 0);
    swkbdSetFeatures(&swkbd, SWKBD_FIXED_WIDTH);

    SwkbdButton button = swkbdInputText(&swkbd, buf, sizeof(buf));
    if (button != SWKBD_BUTTON_CONFIRM)
        return false;

    char *ip = Trim(buf);
    if (strcmp(ip, "auto") != 0 && strcmp(ip, "broadcast") != 0)
    {
        struct in_addr addr;
        if (inet_aton(ip, &addr) == 0)
        {
            SetStatus("IP non valido. Usa auto o un IP come 192.168.1.50.");
            return false;
        }
    }
    else
    {
        strcpy(ip, "auto");
    }

    if (!SaveConfig(ip))
    {
        SetStatus("Errore nel salvataggio della configurazione.");
        return false;
    }

    strncpy(sIp, ip, sizeof(sIp) - 1);
    sIp[sizeof(sIp) - 1] = 0;
    SetStatus("IP salvato: %s. Riavvia il gioco.", sIp);
    return true;
}

int main(int argc, char **argv)
{
    (void)argc;
    (void)argv;

    gfxInitDefault();
    consoleInit(GFX_TOP, &sTop);
    consoleInit(GFX_BOTTOM, &sBottom);

    if (R_FAILED(fsInit()))
    {
        consoleSelect(&sTop);
        consoleClear();
        printf("ERRORE: impossibile accedere alla SD.\n\nPremi B per uscire.\n");
        while (aptMainLoop())
        {
            hidScanInput();
            if (hidKeysDown() & (KEY_B | KEY_START))
                break;
            gspWaitForVBlank();
        }
        gfxExit();
        return 1;
    }

    ReadConfig();

    if (!FileExists(PLUGIN_PATH))
    {
        if (InstallPlugin())
            SetStatus("Plugin installato automaticamente.");
        else
            SetStatus("Installazione fallita: controlla la SD.");
    }

    DrawUI();

    while (aptMainLoop())
    {
        hidScanInput();
        u32 keys = hidKeysDown();

        if (keys & (KEY_B | KEY_START))
            break;

        if (keys & KEY_A)
        {
            if (InstallPlugin())
                SetStatus("Plugin installato. Riavvia la console.");
            else
                SetStatus("Errore installazione. Controlla la SD.");
            DrawUI();
        }
        else if (keys & KEY_X)
        {
            AskIp();
            DrawUI();
        }
        else if (keys & KEY_Y)
        {
            RemovePlugin();
            SetStatus("Plugin rimosso dalla SD.");
            DrawUI();
        }

        gspWaitForVBlank();
    }

    fsExit();
    gfxExit();
    return 0;
}
