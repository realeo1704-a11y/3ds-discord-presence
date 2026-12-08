# 3DS Discord Presence

Mostra sul tuo profilo Discord il gioco che stai giocando sulla Nintendo 3DS, in tempo reale.

![Platform](https://img.shields.io/badge/3DS-Luma3DS%20Plugin-ff4d6d)
![Helper](https://img.shields.io/badge/PC-Windows%2010%2F11%20x64-5865F2)
![License](https://img.shields.io/badge/license-GPL--3.0-blue)

> **In breve:** installi il plugin sulla 3DS, avvii il piccolo programma sul PC e apri Discord desktop. Su Discord comparirà **Playing Nintendo 3DS** con il nome del gioco nei dettagli e il tempo di gioco.

---

## Perché serve un programma sul PC?

Discord Rich Presence funziona tramite una **named pipe locale** (<code>\\.\pipe\discord-ipc-*</code>) disponibile solo sul computer dove è aperto Discord. La 3DS non può raggiungere quella pipe tramite la rete.

Il plugin sulla console invia quindi solo un piccolo pacchetto UDP con il Title ID del gioco; il programma per PC lo riceve e aggiorna Discord tramite l'RPC locale ufficiale.

Questa scelta è volutamente **conforme ai ToS di Discord**:

- non viene usato il token del tuo account;
- non viene simulato un client Discord (selfbot);
- non vengono chieste password;
- l'unico dato richiesto è l'**Application ID** di una tua app Discord gratuita.

---

## Come funziona

<pre><code>3DS con Luma3DS
  └─ plugin default.3gx  ── UDP :5005 ──►  3DS Discord Presence.exe (PC)
                                              └─ Discord IPC locale ──► Discord desktop
</code></pre>

1. Luma3DS carica il plugin nel processo del gioco.
2. Il plugin legge il Title ID del gioco e invia un heartbeat UDP.
3. Il programma PC riconosce il gioco nel database incluso e imposta la presenza.
4. Se la 3DS smette di inviare pacchetti (gioco chiuso, console spenta, Wi-Fi assente), la presenza viene rimossa dopo il timeout.

---

## Cosa serve

| Componente | Requisiti |
|---|---|
| Console | Nintendo 3DS / 2DS / New 3DS con **Luma3DS** e **Plugin Loader** attivo |
| PC | Windows 10 o 11, 64 bit |
| Rete | 3DS e PC sulla **stessa rete Wi-Fi/LAN** |
| Discord | **Discord desktop** aperto sul PC (non va bene il sito nel browser) |
| Account Discord | Un'app Discord gratuita creata da te, per ottenere l'Application ID |

Non serve un bot, un server, un abbonamento o un token.

---

## Installazione rapida

### 1. Scarica i file

Dalla pagina [Releases](https://github.com/realeo1704-a11y/3ds-discord-presence/releases/latest) scarica:

- **<code>3DSDiscordPresence.cia</code>** — installer e configuratore per la 3DS;
- **<code>3DSDiscordPresence.exe</code>** — programma per il PC.

Nella stessa release trovi anche **<code>default.3gx</code>** per l'installazione manuale.

### 2. Installa il CIA sulla 3DS

1. Copia <code>3DSDiscordPresence.cia</code> sulla SD.
2. Installalo con **FBI** (o un altro installer CIA).
3. Avvialo dal menu HOME.

Il programma CIA:

- installa <code>sdmc:/luma/plugins/default.3gx</code>;
- usa <code>sdmc:/3ds/discord-presence/config.txt</code> (viene creato quando premi **X**);
- permette di scegliere l'IP del PC con **X**;
- con **Y** rimuove il plugin e ripristina un eventuale plugin precedente salvato come <code>default.3gx.bak</code>.

> Il CIA è solo un installer/configuratore: **non resta in esecuzione**. Il componente che gira durante i giochi è il plugin <code>.3gx</code>.

### 3. Attiva il Plugin Loader di Luma3DS

1. Sulla 3DS apri il menu Rosalina con **L + Down + Select**.
2. Apri **Plugin Loader**.
3. Attiva il caricamento dei plugin.
4. **Riavvia la console.**

Senza Plugin Loader il file <code>.3gx</code> non viene caricato.

### 4. Configura la rete

La configurazione predefinita usa il **broadcast UDP** sulla porta **5005**: di solito funziona senza inserire l'IP.

Se il broadcast è bloccato dalla rete:

1. Apri il CIA **3DS Discord Presence**.
2. Premi **X**.
3. Inserisci l'IP locale del PC, ad esempio <code>192.168.1.50</code>.
4. Riavvia il gioco.

Per conoscere l'IP del PC: apri il Prompt dei comandi e digita <code>ipconfig</code>, oppure guarda le impostazioni di rete di Windows.

### 5. Crea la tua app Discord

1. Apri il [Discord Developer Portal](https://discord.com/developers/applications).
2. Clicca **New Application**.
3. Chiamala **Nintendo 3DS** (o il nome che vuoi vedere nella riga "Playing ...").
4. Accetta i termini e crea l'app.
5. Nella pagina **General Information** copia l'**Application ID** (un numero di 17–20 cifre).

Non serve creare un bot, aggiungere redirect o invitare l'app su un server. L'Application ID non è un segreto, ma non pubblicarlo insieme a token o password.

### 6. Avvia il programma PC

1. Apri <code>3DSDiscordPresence.exe</code>.
2. Al primo avvio incolla l'Application ID.
3. Se Windows chiede l'accesso alla rete, consenti l'accesso alle **reti private**.
4. Lascia **Discord desktop aperto**.
5. Avvia un gioco sulla 3DS.

Dopo qualche secondo dovresti vedere la presenza. Il programma resta nella tray; fai doppio clic sull'icona per vedere stato e log.

---

## Configurazione

### File del plugin

Percorso:

<pre><code>sdmc:/3ds/discord-presence/config.txt
</code></pre>

Esempio con broadcast automatico:

<pre><code class="language-ini">ip=auto
port=5005
</code></pre>

Esempio con IP fisso del PC:

<pre><code class="language-ini">ip=192.168.1.50
port=5005
</code></pre>

Valori accettati per <code>ip</code>:

- <code>auto</code> o <code>broadcast</code> → invio a <code>255.255.255.255</code>;
- un indirizzo IPv4 valido → invio diretto al PC.

Se cambi la porta nel programma PC, aggiorna anche <code>port=</code> nel file della 3DS.

### Programma PC

Dalla tray:

- **Stato e log** — connessione Discord, ultimo pacchetto, gioco, Title ID, sorgente;
- **Impostazioni** — Application ID, porta UDP, timeout, avvio automatico;
- **Simula 3DS** — prova Minecraft, Pokémon X, Super Mario 3D Land o la rimozione della presenza;
- **Riconnetti Discord** — forza la riconnessione;
- **Apri cartella log** — apre <code>%APPDATA%\3DSDiscordPresence\helper.log</code>.

Impostazioni predefinite consigliate:

| Impostazione | Valore |
|---|---|
| Porta UDP | <code>5005</code> |
| Timeout 3DS | <code>25</code> secondi |
| Avvio con Windows | facoltativo |

---

## Risoluzione dei problemi

| Problema | Cosa controllare |
|---|---|
| Non compare nulla su Discord | Discord **desktop** aperto? Application ID corretto? Plugin Loader attivo? Console riavviata? |
| Il programma dice "Application ID non configurato" | Apri Impostazioni e incolla l'ID di 17–20 cifre. |
| "Discord non è in esecuzione oppure l'IPC non è disponibile" | Avvia l'app Discord desktop e premi **Riconnetti Discord**. |
| La 3DS non viene rilevata | Stessa rete? IP corretto? Firewall di Windows? Prova l'IP diretto invece del broadcast. |
| Funziona solo su un PC ma non su un altro | Il broadcast può raggiungere più PC: usa l'IP diretto nella configurazione della 3DS. |
| La presenza resta dopo aver chiuso il gioco | Attendi il timeout (25 s) o chiudi/riapri il programma PC. |
| Windows SmartScreen blocca l'EXE | L'eseguibile non è firmato: **Ulteriori informazioni → Esegui comunque**. |
| Il plugin non si carica | Controlla <code>sdmc:/luma/plugins/default.3gx</code>, abilita Plugin Loader e riavvia la console. |
| Luma mostra **Outdated plugin file** / `0xD8E07402` | Rimuovi i vecchi plugin anche dalle cartelle col Title ID (es. <code>luma/plugins/00040000001B8700/</code>) e reinstalla l'ultima versione del CIA. |
| Un altro plugin "default" è scomparso | L'installer salva quello precedente in <code>default.3gx.bak</code> e lo ripristina con **Y**. |

### Firewall di Windows

Se il rilevamento non funziona:

1. Apri **Windows Security → Firewall e protezione dalla rete**.
2. **Consenti un'app attraverso il firewall**.
3. Aggiungi <code>3DSDiscordPresence.exe</code>.
4. Abilita almeno **Reti private**.

Il programma ascolta UDP sulla porta 5005 su tutte le interfacce.

### Log

Il log si trova in:

<pre><code>%APPDATA%\3DSDiscordPresence\helper.log
</code></pre>

Contiene connessioni Discord, pacchetti ricevuti e timeout. Non contiene token o password.

---

## Note e limiti

- **Minecraft: New Nintendo 3DS Edition** e la maggior parte dei giochi 3DS sono supportati; il nome viene cercato nel database incluso. Se un Title ID non è presente, viene mostrato un nome generico.
- Il plugin viene caricato **nel processo del gioco** da Luma3DS: non è un'app in background separata e non può funzionare senza Luma3DS/Plugin Loader.
- La presenza appare sul **profilo Discord** e può essere vista dagli amici, in base alle impostazioni di privacy di Discord.
- Il programma PC è necessario: la 3DS non può usare direttamente l'IPC locale di Discord.
- Non usare token dell'account, selfbot o automazioni non ufficiali: oltre a essere rischiose, violano i ToS di Discord.
- Questo è un progetto homebrew non ufficiale, non affiliato a Nintendo, Discord o Luma3DS. Nessun supporto per pirateria o giochi non posseduti.
- I nomi dei giochi appartengono ai rispettivi proprietari.

---

## Compilare dai sorgenti

### Prerequisiti

- [devkitPro](https://devkitpro.org/) con <code>devkitARM</code>, <code>libctru</code>, <code>makerom</code>, <code>bannertool</code>;
- [3gxtool](https://gitlab.com/ThePixellizer/3gxtool) nel <code>PATH</code>;
- .NET SDK 9 per il programma PC.

### Plugin 3DS

<pre><code class="language-bash">export DEVKITPRO=/opt/devkitpro
export DEVKITARM=$DEVKITPRO/devkitARM
export PATH=$DEVKITPRO/tools/bin:$DEVKITARM/bin:$PATH

make -C plugin
</code></pre>

Produce <code>plugin/default.3gx</code>. Se <code>3gxtool</code> non è nel PATH:

<pre><code class="language-bash">make -C plugin THREEGXTOOL=/percorso/3gxtool
</code></pre>

### CIA installer

<pre><code class="language-bash">make -C installer cia
</code></pre>

Produce <code>installer/installer.cia</code>. Il target copia automaticamente <code>plugin/default.3gx</code> in <code>installer/data/</code>.

### Programma PC

<pre><code class="language-powershell">dotnet publish helper/3DSDiscordPresence.csproj -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true -o dist
</code></pre>

### Test

<pre><code class="language-powershell">dotnet run --project helper.tests -c Release
</code></pre>

I test verificano database titoli, ricezione UDP, watchdog, protocollo Discord IPC e integrazione completa con un Discord simulato.

---

## Struttura del progetto

<pre><code>plugin/        plugin Luma3DS (.3gx) e configurazione UDP
installer/     CIA installer/configuratore, banner e icona
helper/        programma Windows (tray, UDP, Discord IPC)
helper.tests/  test del programma PC
data/          database dei titoli 3DS incorporato nell'EXE
</code></pre>

---

## Crediti

- **Luma3DS** e **Luma3DS Plugin Loader** — API e modello di esecuzione dei plugin.
- **Nanquitas / Luma3DS-Plugin-sample** — esempio di plugin.
- **etsukow / Luma3DS-Plugin-DiscordRPC** — riferimento per il flusso UDP e l'integrazione Discord RPC.
- **The Pixellizer Group / 3gxtool** — creazione dei file <code>.3gx</code>.
- **devkitPro / libctru** — toolchain e libreria 3DS.
- **Discord** — RPC locale e Developer Portal.
- Database titoli della comunità 3DS (3dsdb / hacks.guide).

---

## Licenza

Codice distribuito con **GNU General Public License v3.0**. Vedi [LICENSE](LICENSE) e [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

Le parti di terze parti mantengono le rispettive licenze:

- Luma3DS Plugin Loader: GPL-3.0;
- 3gxtool: MIT (Copyright 2017-2022 The Pixellizer Group);
- Luma3DS-Plugin-DiscordRPC: MIT (Copyright etsukow);
- libctru: zlib.

---

**Non affiliato con Nintendo, Discord o Luma3DS.** Usa il progetto solo con giochi e console di tua proprietà.
