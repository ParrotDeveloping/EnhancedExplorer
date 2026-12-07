// Evde Silah — a Script Hook V plugin for GTA V (Legacy and Enhanced), story mode.
//
// Lets the player draw and fire weapons and fight anywhere outside missions, also inside safehouses, and makes
// the people nearby (Michael, Trevor, Franklin, Amanda, the family...) targetable and hurtable like anyone else.
// Settings: EvdeSilah.ini next to the game exe. Log: EvdeSilah.log (also records what blocks weapons, so the
// right game script can be named in the ini if the blocks still win).
//
// Built with MinGW; Script Hook V functions are looked up at runtime by their exported names, so no SDK is needed.

#include <windows.h>
#include <cstdint>
#include <cstring>
#include <cstdio>
#include <cstdarg>
#include <string>
#include <set>
#include <vector>
#include <cstdlib>
#include <type_traits>

// ------------------------------------------------------------------------------------------ Script Hook V

using FnScriptRegister = void (*)(HMODULE, void (*)());
using FnScriptUnregister = void (*)(HMODULE);
using FnScriptWait = void (*)(DWORD);
using FnNativeInit = void (*)(uint64_t);
using FnNativePush64 = void (*)(uint64_t);
using FnNativeCall = uint64_t *(*)();
using FnWorldGetAllPeds = int (*)(int *, int);

static FnScriptRegister pScriptRegister;
static FnScriptUnregister pScriptUnregister;
static FnScriptWait pScriptWait;
static FnNativeInit pNativeInit;
static FnNativePush64 pNativePush64;
static FnNativeCall pNativeCall;
static FnWorldGetAllPeds pWorldGetAllPeds;

static bool LoadScriptHook()
{
    HMODULE shv = GetModuleHandleW(L"ScriptHookV.dll");
    if (!shv) shv = LoadLibraryW(L"ScriptHookV.dll");
    if (!shv) return false;
    pScriptRegister = (FnScriptRegister)GetProcAddress(shv, "?scriptRegister@@YAXPEAUHINSTANCE__@@P6AXXZ@Z");
    pScriptUnregister = (FnScriptUnregister)GetProcAddress(shv, "?scriptUnregister@@YAXPEAUHINSTANCE__@@@Z");
    pScriptWait = (FnScriptWait)GetProcAddress(shv, "?scriptWait@@YAXK@Z");
    pNativeInit = (FnNativeInit)GetProcAddress(shv, "?nativeInit@@YAX_K@Z");
    pNativePush64 = (FnNativePush64)GetProcAddress(shv, "?nativePush64@@YAX_K@Z");
    pNativeCall = (FnNativeCall)GetProcAddress(shv, "?nativeCall@@YAPEA_KXZ");
    pWorldGetAllPeds = (FnWorldGetAllPeds)GetProcAddress(shv, "?worldGetAllPeds@@YAHPEAHH@Z");
    return pScriptRegister && pScriptUnregister && pScriptWait && pNativeInit && pNativePush64 && pNativeCall;
}

template <typename T> static void Push(T value)
{
    uint64_t v = 0;
    static_assert(sizeof(T) <= sizeof(uint64_t), "native argument too large");
    std::memcpy(&v, &value, sizeof(T));
    pNativePush64(v);
}

template <typename R = void, typename... Args> static R Invoke(uint64_t hash, Args... args)
{
    pNativeInit(hash);
    (Push(args), ...);
    uint64_t *result = pNativeCall();
    if constexpr (!std::is_void_v<R>) { R r; std::memcpy(&r, result, sizeof(R)); return r; }
}

struct Vector3 { float x; DWORD _px; float y; DWORD _py; float z; DWORD _pz; };
using Ped = int; using Player = int; using Hash = uint32_t; using BOOL_ = int;

// natives (hashes checked against alloc8or's NativeDB)
static Ped PLAYER_PED_ID() { return Invoke<Ped>(0xD80958FC74E988A6); }
static Player PLAYER_ID() { return Invoke<Player>(0x4F8644AF03D0E0D6); }
static Hash GET_HASH_KEY(const char *s) { return Invoke<Hash>(0xD24D37CC275948CC, s); }
static bool DOES_ENTITY_EXIST(int e) { return Invoke<BOOL_>(0x7239B21A38F536BA, e) != 0; }
static bool IS_ENTITY_DEAD(int e) { return Invoke<BOOL_>(0x5F9532F3B5CC2551, e, 0) != 0; }
static Vector3 GET_ENTITY_COORDS(int e) { return Invoke<Vector3>(0x3FEF770D40960D5A, e, 1); }
static bool IS_PED_A_PLAYER(Ped p) { return Invoke<BOOL_>(0x12534C348C6CB68B, p) != 0; }
static bool GET_MISSION_FLAG() { return Invoke<BOOL_>(0xA33CDCCDA663159E) != 0; }
static bool IS_CUTSCENE_PLAYING() { return Invoke<BOOL_>(0xD3C2E180A40F031E) != 0; }
static bool IS_PLAYER_PLAYING(Player p) { return Invoke<BOOL_>(0x5E9564D8246B909A, p) != 0; }
static int GET_GAME_TIMER() { return Invoke<int>(0x9CD27B0045628463); }
static void ENABLE_CONTROL_ACTION(int pad, int action) { Invoke(0x351220255D64C155, pad, action, 1); }
static bool IS_CONTROL_ENABLED(int pad, int action) { return Invoke<BOOL_>(0x1CEA6BFDF248E5D9, pad, action) != 0; }
static void SET_PED_CAN_SWITCH_WEAPON(Ped p, bool on) { Invoke(0xED7F7EFE9FABF340, p, on ? 1 : 0); }
static void SET_CAN_ATTACK_FRIENDLY(Ped p, bool on) { Invoke(0xB3B1CB349FF9C75D, p, on ? 1 : 0, 0); }
static void SET_PED_CAN_BE_TARGETTED(Ped p, bool on) { Invoke(0x63F58F7C80513AAD, p, on ? 1 : 0); }
static void SET_PED_CAN_BE_TARGETTED_BY_PLAYER(Ped p, Player pl, bool on) { Invoke(0x66B57B72E0836A76, p, pl, on ? 1 : 0); }
static void SET_ENTITY_INVINCIBLE(int e, bool on) { Invoke(0x3882114BDE571AD4, e, on ? 1 : 0, 0); }
static void SET_ENTITY_CAN_BE_DAMAGED(int e, bool on) { Invoke(0x1760FFA8AB074D66, e, on ? 1 : 0); }
static void SET_ENTITY_PROOFS_OFF(int e) { Invoke(0xFAEE099C6F890BB8, e, 0, 0, 0, 0, 0, 0, 0, 0); }
static void SET_PED_CAN_RAGDOLL(Ped p, bool on) { Invoke(0xB128377056A54E2A, p, on ? 1 : 0); }
static bool GET_PED_CONFIG_FLAG(Ped p, int f) { return Invoke<BOOL_>(0x7EE53118C892B513, p, f, 1) != 0; }
static void SET_PED_CONFIG_FLAG(Ped p, int f, bool on) { Invoke(0x1913FE4CBF41C463, p, f, on ? 1 : 0); }
static int GET_INTERIOR_FROM_ENTITY(int e) { return Invoke<int>(0x2107BA504071A6BB, e); }
static Hash GET_SELECTED_PED_WEAPON(Ped p) { return Invoke<Hash>(0x0A6DB4965674D243, p); }
static int GET_RELATIONSHIP_BETWEEN_PEDS(Ped a, Ped b) { return Invoke<int>(0xEBA5AD3A0EAF7121, a, b); }
static Hash GET_PED_RELATIONSHIP_GROUP_HASH(Ped p) { return Invoke<Hash>(0x7DBDD04862D95F04, p); }
static void SET_PED_RELATIONSHIP_GROUP_HASH(Ped p, Hash g) { Invoke(0xC80A74AC829DDD92, p, g); }
static void ADD_RELATIONSHIP_GROUP(const char *name, Hash *out) { Invoke<BOOL_>(0xF372BC22FCB88606, name, out); }
static void SET_RELATIONSHIP_BETWEEN_GROUPS(int rel, Hash a, Hash b) { Invoke(0xBF25EB89375A37AD, rel, a, b); }
static void SCRIPT_THREAD_ITERATOR_RESET() { Invoke(0xDADFADA5A20143A8); }
static int SCRIPT_THREAD_ITERATOR_GET_NEXT_THREAD_ID() { return Invoke<int>(0x30B4FA1C82DD4B9F); }
static const char *GET_NAME_OF_SCRIPT_WITH_THIS_ID(int id) { return Invoke<const char *>(0x05A42BA9FC8DA96B, id); }
static bool IS_PED_IN_ANY_VEHICLE(Ped p) { return Invoke<BOOL_>(0x997ABD671D25CA0B, p, 0) != 0; }
static bool IS_DISABLED_CONTROL_PRESSED(int pad, int action) { return Invoke<BOOL_>(0xE2587F8CBBD87B1D, pad, action) != 0; }
static bool IS_PLAYER_SWITCH_IN_PROGRESS() { return Invoke<BOOL_>(0xD9D2CFFF49FAB35F) != 0; }
static void TERMINATE_ALL_SCRIPTS_WITH_THIS_NAME(const char *n) { Invoke(0x9DC711BC69C548DF, n); }

static void Log(const char *fmt, ...)
{
    static std::wstring path;
    if (path.empty())
    {
        wchar_t p[MAX_PATH]; GetModuleFileNameW(nullptr, p, MAX_PATH);
        path = p; path = path.substr(0, path.find_last_of(L'\\')) + L"\\EvdeSilah.log";
        _wremove(path.c_str());
    }
    FILE *f = _wfopen(path.c_str(), L"a");
    if (!f) return;
    SYSTEMTIME st; GetLocalTime(&st);
    fprintf(f, "[%02d:%02d:%02d] ", st.wHour, st.wMinute, st.wSecond);
    va_list a; va_start(a, fmt); vfprintf(f, fmt, a); va_end(a);
    fputc('\n', f); fclose(f);
}

// ------------------------------------------------------------------------------------------ settings

struct Settings
{
    bool weapons = true;      // allow drawing / firing weapons and fighting everywhere (also safehouses)
    bool hitFriends = true;   // story characters, family and other friendly people can be targeted and hurt
    bool inMissions = false;  // also during missions (may break missions)
    float range = 60.0f;      // people this close to the player are made hurtable
    std::vector<std::string> killScripts; // game scripts to stop while outside missions (they block weapons)
};
static Settings g_set;
static std::wstring g_ini;
static bool g_autoFind = true;    // find the game script that blocks weapons at home by itself

static void LoadSettings()
{
    wchar_t p[MAX_PATH]; GetModuleFileNameW(nullptr, p, MAX_PATH);
    std::wstring ini = p; ini = ini.substr(0, ini.find_last_of(L'\\')) + L"\\EvdeSilah.ini";
    g_ini = ini;
    if (GetFileAttributesW(ini.c_str()) == INVALID_FILE_ATTRIBUTES)
    {
        WritePrivateProfileStringW(L"Ayarlar", L"Silahlar", L"1", ini.c_str());
        WritePrivateProfileStringW(L"Ayarlar", L"DostlaraVurma", L"1", ini.c_str());
        WritePrivateProfileStringW(L"Ayarlar", L"GorevdeDeCalis", L"0", ini.c_str());
        WritePrivateProfileStringW(L"Ayarlar", L"Mesafe", L"60", ini.c_str());
    }
    wchar_t buf[1024];
    GetPrivateProfileStringW(L"Ayarlar", L"KapatilacakBetikler", L"?", buf, 1024, ini.c_str());
    if (buf[0] == L'?' && buf[1] == 0)   // key missing: add it so it can be filled in
    {
        WritePrivateProfileStringW(L"Ayarlar", L"KapatilacakBetikler", L"", ini.c_str());
        buf[0] = 0;
    }
    char list[1024]; WideCharToMultiByte(CP_UTF8, 0, buf, -1, list, sizeof list, nullptr, nullptr);
    for (char *tok = strtok(list, ", ;"); tok; tok = strtok(nullptr, ", ;")) g_set.killScripts.push_back(tok);

    g_set.weapons = GetPrivateProfileIntW(L"Ayarlar", L"Silahlar", 1, ini.c_str()) != 0;
    g_set.hitFriends = GetPrivateProfileIntW(L"Ayarlar", L"DostlaraVurma", 1, ini.c_str()) != 0;
    g_set.inMissions = GetPrivateProfileIntW(L"Ayarlar", L"GorevdeDeCalis", 0, ini.c_str()) != 0;
    g_set.range = (float)GetPrivateProfileIntW(L"Ayarlar", L"Mesafe", 60, ini.c_str());
    if (g_set.range < 10) g_set.range = 10;
    g_autoFind = GetPrivateProfileIntW(L"Ayarlar", L"OtomatikBul", 1, ini.c_str()) != 0;
}

// ------------------------------------------------------------------------------------------ main loop

// attack, aim, weapon wheel and scrolling, melee, reload, weapon select keys, vehicle drive-by
static const int kWeaponControls[] = { 14, 15, 16, 17, 24, 25, 37, 45, 47, 58, 69, 70, 91, 92, 99, 100, 114, 140, 141, 142, 143,
                                       157, 158, 159, 160, 161, 162, 163, 164, 165, 257, 261, 262, 263, 264 };
enum { PCF_DISABLE_MELEE = 122 };

static Hash g_targetGroup;    // friendly people are moved here: neutral to the player, so they can be attacked
static Hash g_playerGroup;

static void MakeHurtable(Ped player, Player pl)
{
    if (!pWorldGetAllPeds) return;
    static int peds[1024];
    int n = pWorldGetAllPeds(peds, 1024);
    Vector3 pp = GET_ENTITY_COORDS(player);
    for (int i = 0; i < n; i++)
    {
        Ped p = peds[i];
        if (p == player || !DOES_ENTITY_EXIST(p) || IS_PED_A_PLAYER(p) || IS_ENTITY_DEAD(p)) continue;
        Vector3 e = GET_ENTITY_COORDS(p);
        float dx = e.x - pp.x, dy = e.y - pp.y, dz = e.z - pp.z;
        if (dx * dx + dy * dy + dz * dz > g_set.range * g_set.range) continue;
        SET_PED_CAN_BE_TARGETTED(p, true);
        SET_PED_CAN_BE_TARGETTED_BY_PLAYER(p, pl, true);
        SET_ENTITY_INVINCIBLE(p, false);
        SET_ENTITY_CAN_BE_DAMAGED(p, true);
        SET_ENTITY_PROOFS_OFF(p);
        SET_PED_CAN_RAGDOLL(p, true);
        // companion / respect / like: the game will not let the player hit them, so make them neutral
        int rel = GET_RELATIONSHIP_BETWEEN_PEDS(p, player);
        if (rel >= 0 && rel <= 2 && GET_PED_RELATIONSHIP_GROUP_HASH(p) != g_targetGroup)
        {
            SET_PED_RELATIONSHIP_GROUP_HASH(p, g_targetGroup);
            Log("dost kişi hedeflenebilir yapıldı (ped %d, ilişki %d)", p, rel);
        }
    }
}

// Lists the running game scripts and logs the ones that started or stopped since the last call.
static void LogScriptChanges(const char *why)
{
    static std::set<std::string> last;
    std::set<std::string> now;
    SCRIPT_THREAD_ITERATOR_RESET();
    for (int id = SCRIPT_THREAD_ITERATOR_GET_NEXT_THREAD_ID(), guard = 0; id != 0 && guard < 512; id = SCRIPT_THREAD_ITERATOR_GET_NEXT_THREAD_ID(), guard++)
        if (const char *n = GET_NAME_OF_SCRIPT_WITH_THIS_ID(id)) now.insert(n);
    std::string added, removed;
    for (auto &s : now) if (!last.count(s)) added += s + " ";
    for (auto &s : last) if (!now.count(s)) removed += s + " ";
    if (last.empty()) Log("[%s] çalışan betikler: %s", why, added.c_str());
    else if (!added.empty() || !removed.empty()) Log("[%s] betik başladı: %s| durdu: %s", why, added.c_str(), removed.c_str());
    last = now;
}

// ------------------------------------------------------------------------------------------ blocker finder

// Some game scripts (the family scene at a safehouse, and the like) block weapons and fighting every frame in
// ways enabling controls cannot undo. When weapons stay blocked outside a mission, these candidates are stopped
// one at a time; the one whose stop lifts the block is written to the ini (KapatilacakBetikler) and from then on
// stopped whenever the block comes back. Scripts that run the game itself (player_controller, building_controller,
// main_persistent...) are never touched.
static const char *const kCandidates[] = {
    "family_scene_m", "family_scene_f0", "family_scene_f1", "family_scene_t0", "family_scene_t1",
    "savegame_bed", "wardrobe_sp", "ob_tv", "context_controller", "restrictedAreas", "controller_AmbientArea",
};

static bool IsScriptRunning(const char *name)
{
    SCRIPT_THREAD_ITERATOR_RESET();
    for (int id = SCRIPT_THREAD_ITERATOR_GET_NEXT_THREAD_ID(), guard = 0; id != 0 && guard < 512; id = SCRIPT_THREAD_ITERATOR_GET_NEXT_THREAD_ID(), guard++)
        if (const char *n = GET_NAME_OF_SCRIPT_WITH_THIS_ID(id)) if (_stricmp(n, name) == 0) return true;
    return false;
}

static void SaveKillList()
{
    std::string joined;
    for (auto &k : g_set.killScripts) { if (!joined.empty()) joined += ","; joined += k; }
    wchar_t w[1024]; MultiByteToWideChar(CP_UTF8, 0, joined.c_str(), -1, w, 1024);
    WritePrivateProfileStringW(L"Ayarlar", L"KapatilacakBetikler", w, g_ini.c_str());
}

struct BlockerFinder
{
    int blockedSince = 0;
    int next = 0;                 // next candidate to try
    const char *pending = nullptr; // candidate just stopped, waiting to see if the block lifts
    int pendingAt = 0;

    // blocked: weapons/fighting were disabled this frame before our script ran
    void Update(bool blocked, int now)
    {
        if (pending)
        {
            if (!blocked)
            {
                Log("ENGEL BULUNDU: '%s' betiği silahları engelliyordu; ini'ye yazıldı", pending);
                g_set.killScripts.push_back(pending);
                SaveKillList();
                pending = nullptr;
                return;
            }
            if (now - pendingAt < 1500) return;
            Log("'%s' durduruldu ama engel sürüyor", pending);
            pending = nullptr;
        }
        if (!blocked) { blockedSince = 0; return; }
        if (blockedSince == 0) { blockedSince = now; return; }
        if (now - blockedSince < 1500) return;

        // the block persists: stop the scripts already known to block, then try the next candidate
        for (auto &k : g_set.killScripts) if (IsScriptRunning(k.c_str())) { TERMINATE_ALL_SCRIPTS_WITH_THIS_NAME(k.c_str()); Log("bilinen engel betiği durduruldu: %s", k.c_str()); blockedSince = now; return; }
        if (!g_autoFind) return;
        while (next < (int)(sizeof kCandidates / sizeof kCandidates[0]))
        {
            const char *c = kCandidates[next++];
            if (!IsScriptRunning(c)) continue;
            Log("engel aranıyor: '%s' durduruluyor", c);
            TERMINATE_ALL_SCRIPTS_WITH_THIS_NAME(c);
            pending = c; pendingAt = now;
            return;
        }
        if (next == (int)(sizeof kCandidates / sizeof kCandidates[0])) { Log("aday betiklerin hiçbiri engeli kaldırmadı"); next++; }
    }
};

static void ScriptMain()
{
    LoadSettings();
    ADD_RELATIONSHIP_GROUP("EVDESILAH_HEDEF", &g_targetGroup);
    g_playerGroup = GET_HASH_KEY("PLAYER");
    SET_RELATIONSHIP_BETWEEN_GROUPS(3, g_targetGroup, g_playerGroup);   // neutral both ways
    SET_RELATIONSHIP_BETWEEN_GROUPS(3, g_playerGroup, g_targetGroup);
    Log("başladı: silahlar=%d dostlara vurma=%d görevde=%d mesafe=%.0f, kapatılacak betik %d",
        g_set.weapons, g_set.hitFriends, g_set.inMissions, g_set.range, (int)g_set.killScripts.size());
    if (!pWorldGetAllPeds) Log("worldGetAllPeds bulunamadı; dostlara vurma çalışmaz");

    int lastScan = 0, lastDiag = 0, lastInterior = -1;
    BlockerFinder finder;
    std::string lastState;
    while (true)
    {
        Player pl = PLAYER_ID();
        Ped player = PLAYER_PED_ID();
        bool active = IS_PLAYER_PLAYING(pl) && !IS_CUTSCENE_PLAYING() && (g_set.inMissions || !GET_MISSION_FLAG());
        int now = GET_GAME_TIMER();

        // diagnostics: what is blocked when our script runs (before we undo it), and which scripts run where
        if (now - lastDiag > 1000)
        {
            lastDiag = now;
            int interior = GET_INTERIOR_FROM_ENTITY(player);
            char st[200];
            std::snprintf(st, sizeof st, "iç mekan=%d görev=%d ateş=%d nişan=%d silah tekerleği=%d yumruk=%d yakın-dövüş-kapalı=%d silah=0x%08X",
                          interior, GET_MISSION_FLAG() ? 1 : 0, IS_CONTROL_ENABLED(0, 24), IS_CONTROL_ENABLED(0, 25), IS_CONTROL_ENABLED(0, 37),
                          IS_CONTROL_ENABLED(0, 140), GET_PED_CONFIG_FLAG(player, PCF_DISABLE_MELEE) ? 1 : 0, GET_SELECTED_PED_WEAPON(player));
            if (lastState != st) { Log("%s", st); lastState = st; }
            if (interior != lastInterior) { LogScriptChanges(interior ? "içeri girildi" : "dışarı çıkıldı"); lastInterior = interior; }
        }

        // blocked before we undo it: aim, weapon wheel and melee all disabled while on foot
        // (not while the character wheel is held, a switch runs, or DorduncuKarakter's wheel / wardrobe is open)
        char menu[16] = "";
        bool ourMenu = GetEnvironmentVariableA("DORDUNCU_MENU", menu, sizeof menu) && GetTickCount() - strtoul(menu, nullptr, 10) < 600;
        bool blocked = !IS_CONTROL_ENABLED(0, 25) && !IS_CONTROL_ENABLED(0, 37) && !IS_CONTROL_ENABLED(0, 140) && !IS_PED_IN_ANY_VEHICLE(player)
                       && !ourMenu && !IS_DISABLED_CONTROL_PRESSED(0, 19) && !IS_PLAYER_SWITCH_IN_PROGRESS();
        if (active && g_set.weapons) finder.Update(blocked, now);

        if (active)
        {
            if (g_set.weapons)
            {
                // undo the safehouse / interior blocks the game set this frame
                for (int c : kWeaponControls) ENABLE_CONTROL_ACTION(0, c);
                SET_PED_CAN_SWITCH_WEAPON(player, true);
                if (GET_PED_CONFIG_FLAG(player, PCF_DISABLE_MELEE)) SET_PED_CONFIG_FLAG(player, PCF_DISABLE_MELEE, false);
            }
            if (now - lastScan > 500)
            {
                lastScan = now;
                if (g_set.hitFriends) { SET_CAN_ATTACK_FRIENDLY(player, true); MakeHurtable(player, pl); }
            }
        }
        pScriptWait(0);
    }
}

BOOL APIENTRY DllMain(HMODULE module, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH) { if (LoadScriptHook()) pScriptRegister(module, ScriptMain); }
    else if (reason == DLL_PROCESS_DETACH) { if (pScriptUnregister) pScriptUnregister(module); }
    return TRUE;
}
