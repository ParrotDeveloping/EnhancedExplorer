// Dördüncü Karakter (Fourth Character) — a Script Hook V plugin for GTA V (Legacy and Enhanced).
//
// The character wheel's fourth slot (GTA Online) is turned into a story character: choosing it
// (or pressing the spare key, F9 by default) switches to that character with the game's own sky-camera
// switch. Choosing Michael / Franklin / Trevor while playing as the fourth character switches back to the
// character you came from. The fourth character's position and health are saved between switches and
// sessions. Settings: DorduncuKarakter.ini next to the game exe.
//
// Built with MinGW; Script Hook V functions are looked up at runtime by their exported names, so no
// SDK import library is needed. Story mode only.

#include <windows.h>
#include <cstdint>
#include <cstring>
#include <cstdio>
#include <string>
#include <cstdarg>
#include <cmath>
#include <type_traits>

// ------------------------------------------------------------------------------------------ Script Hook V

using FnScriptRegister = void (*)(HMODULE, void (*)());
using FnScriptUnregister = void (*)(HMODULE);
using FnScriptWait = void (*)(DWORD);
using FnNativeInit = void (*)(uint64_t);
using FnNativePush64 = void (*)(uint64_t);
using FnNativeCall = uint64_t *(*)();

static FnScriptRegister pScriptRegister;
static FnScriptUnregister pScriptUnregister;
static FnScriptWait pScriptWait;
static FnNativeInit pNativeInit;
static FnNativePush64 pNativePush64;
static FnNativeCall pNativeCall;
static HMODULE g_module;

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
    return pScriptRegister && pScriptUnregister && pScriptWait && pNativeInit && pNativePush64 && pNativeCall;
}

static void WAIT(DWORD ms) { pScriptWait(ms); }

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
static void DISABLE_CONTROL_ACTION(int pad, int action) { Invoke(0xFE99B66D079CF6BC, pad, action, 1); }
static bool IS_DISABLED_CONTROL_JUST_PRESSED(int pad, int action) { return Invoke<BOOL_>(0x91AEF906BCA88877, pad, action) != 0; }
static bool IS_DISABLED_CONTROL_JUST_RELEASED(int pad, int action) { return Invoke<BOOL_>(0x305C8DCD79DA8B0F, pad, action) != 0; }
static void REQUEST_MODEL(Hash m) { Invoke(0x963D27A58DF860AC, m); }
static bool HAS_MODEL_LOADED(Hash m) { return Invoke<BOOL_>(0x98A4EB5D89A0C952, m) != 0; }
static void SET_MODEL_AS_NO_LONGER_NEEDED(Hash m) { Invoke(0xE532F5D78798DAAB, m); }
static bool IS_MODEL_IN_CDIMAGE(Hash m) { return Invoke<BOOL_>(0x35B9E0803292B641, m) != 0; }
static Hash GET_HASH_KEY(const char *s) { return Invoke<Hash>(0xD24D37CC275948CC, s); }
static Ped CREATE_PED(int type, Hash m, float x, float y, float z, float h) { return Invoke<Ped>(0xD49F9B0955C367DE, type, m, x, y, z, h, 0, 1); }
static void CHANGE_PLAYER_PED(Player p, Ped ped) { Invoke(0x048189FAC643DEEE, p, ped, 0, 0); }
static void START_PLAYER_SWITCH(Ped from, Ped to, int flags, int type) { Invoke(0xFAA23F2CBA159D67, from, to, flags, type); }
static bool IS_PLAYER_SWITCH_IN_PROGRESS() { return Invoke<BOOL_>(0xD9D2CFFF49FAB35F) != 0; }
static int GET_PLAYER_SWITCH_STATE() { return Invoke<int>(0x470555300D10B2A5); }
static Vector3 GET_ENTITY_COORDS(int e) { return Invoke<Vector3>(0x3FEF770D40960D5A, e, 1); }
static float GET_ENTITY_HEADING(int e) { return Invoke<float>(0xE83D4F9BA2A38914, e); }
static Hash GET_ENTITY_MODEL(int e) { return Invoke<Hash>(0x9F47B058362C84B5, e); }
static bool DOES_ENTITY_EXIST(int e) { return Invoke<BOOL_>(0x7239B21A38F536BA, e) != 0; }
static void SET_ENTITY_AS_MISSION_ENTITY(int e) { Invoke(0xAD738C3085FE7E11, e, 1, 1); }
static void DELETE_ENTITY(int *e) { Invoke(0xAE3CBE5BF394C9C9, e); }
static int GET_ENTITY_HEALTH(int e) { return Invoke<int>(0xEEF059FAD016D209, e); }
static void SET_ENTITY_HEALTH(int e, int hp) { Invoke(0x6B76DC1F3AE6E6A3, e, hp, 0, 0); }
static bool IS_ENTITY_DEAD(int e) { return Invoke<BOOL_>(0x5F9532F3B5CC2551, e, 0) != 0; }
static void SET_PED_DEFAULT_COMPONENT_VARIATION(Ped p) { Invoke(0x45EEE61580806D63, p); }
static int GET_PLAYER_WANTED_LEVEL(Player p) { return Invoke<int>(0xE28E54788CE8F12D, p); }
static bool GET_MISSION_FLAG() { return Invoke<BOOL_>(0xA33CDCCDA663159E) != 0; }
static bool IS_CUTSCENE_PLAYING() { return Invoke<BOOL_>(0xD3C2E180A40F031E) != 0; }
static bool IS_PLAYER_CONTROL_ON(Player p) { return Invoke<BOOL_>(0x49C32D60007AFA47, p) != 0; }
static bool IS_PLAYER_PLAYING(Player p) { return Invoke<BOOL_>(0x5E9564D8246B909A, p) != 0; }
static bool IS_PLAYER_DEAD(Player p) { return Invoke<BOOL_>(0x424D4687FA1E5652, p) != 0; }
static void FREEZE_ENTITY_POSITION(int e, bool on) { Invoke(0x428CA6DBD1094446, e, on ? 1 : 0); }
static void SET_ENTITY_VISIBLE(int e, bool on) { Invoke(0xEA1C610A04DB6BBB, e, on ? 1 : 0, 0); }
static void SET_ENTITY_COLLISION(int e, bool on) { Invoke(0x1A9205C1B9EE827F, e, on ? 1 : 0, 1); }
static void SET_ENTITY_INVINCIBLE(int e, bool on) { Invoke(0x3882114BDE571AD4, e, on ? 1 : 0, 0); }
static void DO_SCREEN_FADE_OUT(int ms) { Invoke(0x891B5B39AC6302AF, ms); }
static void DO_SCREEN_FADE_IN(int ms) { Invoke(0xD4E8E24955024033, ms); }
static bool IS_SCREEN_FADED_OUT() { return Invoke<BOOL_>(0xB16FCE9DDC7BA182) != 0; }
static void REQUEST_COLLISION_AT_COORD(float x, float y, float z) { Invoke(0x07503F7948F491A7, x, y, z); }
static void TASK_STAND_STILL(Ped p, int ms) { Invoke(0x919BE13EED931959, p, ms); }
static void SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(Ped p, bool on) { Invoke(0x9F8AA94D6D97DBF4, p, on ? 1 : 0); }
static int GET_GAME_TIMER() { return Invoke<int>(0x9CD27B0045628463); }
static bool IS_DISABLED_CONTROL_PRESSED(int pad, int action) { return Invoke<BOOL_>(0xE2587F8CBBD87B1D, pad, action) != 0; }
static float GET_DISABLED_CONTROL_NORMAL(int pad, int action) { return Invoke<float>(0x11E65974A982637C, pad, action); }
static float GET_DISABLED_CONTROL_UNBOUND_NORMAL(int pad, int action) { return Invoke<float>(0x4F8A26A890FD62FB, pad, action); }
static void SET_PED_AS_NO_LONGER_NEEDED(Ped *p) { Invoke(0x2595DD4236549CE3, p); }
static void TASK_WANDER_STANDARD(Ped p) { Invoke(0xBB9CE077274F6A1B, p, 10.0f, 10); }
static void CLEAR_PED_TASKS(Ped p) { Invoke(0xE1EF3C1216AFF2CD, p); }
static bool IS_PED_IN_ANY_VEHICLE(Ped p) { return Invoke<BOOL_>(0x997ABD671D25CA0B, p, 0) != 0; }
static int GET_VEHICLE_PED_IS_IN(Ped p) { return Invoke<int>(0x9A9112A0FE9A4713, p, 0); }
static Ped GET_PED_IN_VEHICLE_SEAT(int veh, int seat) { return Invoke<Ped>(0xBB40DD2270B65366, veh, seat, 0); }
static void TASK_VEHICLE_DRIVE_WANDER(Ped p, int veh, float speed, int style) { Invoke(0x480142959D337D00, p, veh, speed, style); }
static int GET_PED_DRAWABLE_VARIATION(Ped p, int c) { return Invoke<int>(0x67F3780DD425D4FC, p, c); }
static int GET_PED_TEXTURE_VARIATION(Ped p, int c) { return Invoke<int>(0x04A355E041E004E6, p, c); }
static int GET_NUMBER_OF_PED_DRAWABLE_VARIATIONS(Ped p, int c) { return Invoke<int>(0x27561561732A7842, p, c); }
static int GET_NUMBER_OF_PED_TEXTURE_VARIATIONS(Ped p, int c, int d) { return Invoke<int>(0x8F7156A3142A6BAD, p, c, d); }
static void SET_PED_COMPONENT_VARIATION(Ped p, int c, int d, int t, int pal) { Invoke(0x262B14F48D29DE80, p, c, d, t, pal); }
static int GET_NUMBER_OF_PED_PROP_DRAWABLE_VARIATIONS(Ped p, int a) { return Invoke<int>(0x5FAF9754E789FB47, p, a); }
static int GET_NUMBER_OF_PED_PROP_TEXTURE_VARIATIONS(Ped p, int a, int d) { return Invoke<int>(0xA6E7F1CEB523E171, p, a, d); }
static int GET_PED_PROP_INDEX(Ped p, int a) { return Invoke<int>(0x898CC20EA75BACD8, p, a, 0); }
static int GET_PED_PROP_TEXTURE_INDEX(Ped p, int a) { return Invoke<int>(0xE131A28626F81AB2, p, a); }
static void SET_PED_PROP_INDEX(Ped p, int a, int d, int t) { Invoke(0x93376B65A266EB5F, p, a, d, t, 1, 0); }
static void CLEAR_PED_PROP(Ped p, int a) { Invoke(0x0943E5B8E078E76E, p, a, 0); }
static void DRAW_MARKER(int type, float x, float y, float z, float dx, float dy, float dz, float rx, float ry, float rz,
                        float sx, float sy, float sz, int r, int g, int b, int a)
{ Invoke(0x28477EC23D892089, type, x, y, z, dx, dy, dz, rx, ry, rz, sx, sy, sz, r, g, b, a, 0, 0, 2, 0, (const char *)nullptr, (const char *)nullptr, 0); }
static int ADD_BLIP_FOR_COORD(float x, float y, float z) { return Invoke<int>(0x5A039BB0BCA604B6, x, y, z); }
static void SET_BLIP_SPRITE(int b, int s) { Invoke(0xDF735600A4696DAF, b, s); }
static void SET_BLIP_COLOUR(int b, int c) { Invoke(0x03D7FB09E75D6B7E, b, c); }
static void SET_BLIP_AS_SHORT_RANGE(int b, bool on) { Invoke(0xBE8BE4FE60E27B72, b, on ? 1 : 0); }
static void REMOVE_BLIP(int *b) { Invoke(0x86A652570E5F25DD, b); }
static bool DOES_BLIP_EXIST(int b) { return Invoke<BOOL_>(0xA6DB27D19ECBB7DA, b) != 0; }
static int GET_MAIN_PLAYER_BLIP_ID() { return Invoke<int>(0xDCD4EC3F419D02FA); }
static void DISABLE_CONTROL_ACTION_ONLY(int pad, int action) { Invoke(0xFE99B66D079CF6BC, pad, action, 0); }
static bool IS_PAUSE_MENU_ACTIVE() { return Invoke<BOOL_>(0xB0034A223497FFCB) != 0; }
static void REQUEST_STREAMED_TEXTURE_DICT(const char *d) { Invoke(0xDFA2EF8E04127DD5, d, 0); }
static bool HAS_STREAMED_TEXTURE_DICT_LOADED(const char *d) { return Invoke<BOOL_>(0x0145F696AAAAD2E4, d) != 0; }
static void DRAW_RECT(float x, float y, float w, float h, int r, int g, int b, int a) { Invoke(0x3A618A217E5154F0, x, y, w, h, r, g, b, a, 0); }
static void DRAW_SPRITE(const char *dict, const char *name, float x, float y, float w, float h, int a) { Invoke(0xE7FFAE5EBF23D890, dict, name, x, y, w, h, 0.0f, 255, 255, 255, a, 0, 0); }
static float GET_ASPECT_RATIO() { return Invoke<float>(0xF1307EF624A80D87, 0); }
static void SET_TIME_SCALE(float t) { Invoke(0x1D408577D440E81E, t); }
static void HIDE_HUD_AND_RADAR_THIS_FRAME() { Invoke(0x719FF505F097FD20); }
static void DrawText(const char *text, float x, float y, float scale, int r, int g, int b)
{
    Invoke(0x66E0276CC5F6B9DA, 4);            // SET_TEXT_FONT
    Invoke(0x07C837F9A01C34C9, scale, scale); // SET_TEXT_SCALE
    Invoke(0xBE6B23FFA53FB442, r, g, b, 255); // SET_TEXT_COLOUR
    Invoke(0xC02F4DBFB51D988B, 1);            // SET_TEXT_CENTRE
    Invoke(0x2513DFB0FB8400FE);               // SET_TEXT_OUTLINE
    Invoke(0x25FBB336DF1804CB, "STRING");     // BEGIN_TEXT_COMMAND_DISPLAY_TEXT
    Invoke(0x6C188BE134E074AA, text);
    Invoke(0xCD015E5BB0D96A57, x, y, 0);      // END_TEXT_COMMAND_DISPLAY_TEXT
}

static void Log(const char *fmt, ...)
{
    static std::wstring path;
    if (path.empty())
    {
        wchar_t p[MAX_PATH]; GetModuleFileNameW(nullptr, p, MAX_PATH);
        path = p; path = path.substr(0, path.find_last_of(L'\\')) + L"\\DorduncuKarakter.log";
        _wremove(path.c_str());
    }
    FILE *f = _wfopen(path.c_str(), L"a");
    if (!f) return;
    SYSTEMTIME st; GetLocalTime(&st);
    fprintf(f, "[%02d:%02d:%02d.%03d] ", st.wHour, st.wMinute, st.wSecond, st.wMilliseconds);
    va_list a; va_start(a, fmt); vfprintf(f, fmt, a); va_end(a);
    fputc('\n', f); fclose(f);
}

static void Notify(const char *text)
{
    Invoke(0x202709F4C58A0424, "STRING");
    Invoke(0x6C188BE134E074AA, text);
    Invoke<int>(0x2ED7843F8F801023, 0, 1);
}

// controls (eControl)
enum { INPUT_CHARACTER_WHEEL = 19, INPUT_LOOK_LR = 1, INPUT_LOOK_UD = 2, INPUT_SCRIPT_RIGHT_AXIS_X = 220, INPUT_SCRIPT_RIGHT_AXIS_Y = 221,
       INPUT_SELECT_CHARACTER_MICHAEL = 166, INPUT_SELECT_CHARACTER_FRANKLIN = 167, INPUT_SELECT_CHARACTER_TREVOR = 168,
       INPUT_SELECT_CHARACTER_MULTIPLAYER = 169 };

// ------------------------------------------------------------------------------------------ settings

struct Settings
{
    char name[64] = "Amanda";
    char model[64] = "ig_amandatownley";
    float homeX = -806.3f, homeY = 175.0f, homeZ = 72.84f, homeH = 120.0f; // De Santa house living room
    int key = VK_F9;          // spare key that switches like the wheel's fourth slot
    int switchType = 1;       // 0 auto, 1 long (sky camera), 2 medium, 3 short
    int leftBehavior = 1;     // what a character left behind does: 0 stands still, 1 wanders around
    float releaseDistance = 300.0f; // a left-behind character this far away is handed back to the game
    bool hasSaved = false;    // last position of the fourth character
    float x = 0, y = 0, z = 0, h = 0;
    int health = 200;
    float wardX = -811.6f, wardY = 175.2f, wardZ = 76.75f;   // wardrobe: Michael's bedroom closet
    int blipColour = 8;       // pink
};

static Settings g_set;
static std::wstring g_iniPath;

static std::wstring GameDir()
{
    wchar_t p[MAX_PATH];
    GetModuleFileNameW(nullptr, p, MAX_PATH);
    std::wstring s = p;
    return s.substr(0, s.find_last_of(L'\\'));
}

static float ReadF(const wchar_t *sec, const wchar_t *key, float def)
{
    wchar_t buf[64], d[64];
    swprintf(d, 64, L"%f", def);
    GetPrivateProfileStringW(sec, key, d, buf, 64, g_iniPath.c_str());
    return (float)_wtof(buf);
}

static void ReadS(const wchar_t *sec, const wchar_t *key, char *out, int size)
{
    wchar_t buf[128], def[128];
    MultiByteToWideChar(CP_UTF8, 0, out, -1, def, 128);
    GetPrivateProfileStringW(sec, key, def, buf, 128, g_iniPath.c_str());
    WideCharToMultiByte(CP_UTF8, 0, buf, -1, out, size, nullptr, nullptr);
}

static void WriteF(const wchar_t *sec, const wchar_t *key, float v)
{
    wchar_t buf[64];
    swprintf(buf, 64, L"%.3f", v);
    WritePrivateProfileStringW(sec, key, buf, g_iniPath.c_str());
}

static void LoadSettings()
{
    g_iniPath = GameDir() + L"\\DorduncuKarakter.ini";
    if (GetFileAttributesW(g_iniPath.c_str()) == INVALID_FILE_ATTRIBUTES)
    {
        // first run: write the defaults so they can be edited
        WritePrivateProfileStringW(L"Karakter", L"Ad", L"Amanda", g_iniPath.c_str());
        WritePrivateProfileStringW(L"Karakter", L"Model", L"ig_amandatownley", g_iniPath.c_str());
        WriteF(L"Karakter", L"EvX", g_set.homeX); WriteF(L"Karakter", L"EvY", g_set.homeY);
        WriteF(L"Karakter", L"EvZ", g_set.homeZ); WriteF(L"Karakter", L"EvYon", g_set.homeH);
        WritePrivateProfileStringW(L"Ayarlar", L"GecisTuru", L"1", g_iniPath.c_str());
    }
    ReadS(L"Karakter", L"Ad", g_set.name, sizeof g_set.name);
    ReadS(L"Karakter", L"Model", g_set.model, sizeof g_set.model);
    g_set.homeX = ReadF(L"Karakter", L"EvX", g_set.homeX);
    g_set.homeY = ReadF(L"Karakter", L"EvY", g_set.homeY);
    g_set.homeZ = ReadF(L"Karakter", L"EvZ", g_set.homeZ);
    g_set.homeH = ReadF(L"Karakter", L"EvYon", g_set.homeH);
    g_set.key = GetPrivateProfileIntW(L"Ayarlar", L"YedekTus", VK_F9, g_iniPath.c_str());
    g_set.switchType = GetPrivateProfileIntW(L"Ayarlar", L"GecisTuru", 1, g_iniPath.c_str());
    g_set.leftBehavior = GetPrivateProfileIntW(L"Ayarlar", L"BirakilanDavranis", 1, g_iniPath.c_str());
    g_set.releaseDistance = ReadF(L"Ayarlar", L"BirakmaMesafesi", 300.0f);
    if (g_set.releaseDistance < 50.0f) g_set.releaseDistance = 50.0f;
    g_set.hasSaved = GetPrivateProfileIntW(L"Durum", L"Kayitli", 0, g_iniPath.c_str()) != 0;
    g_set.x = ReadF(L"Durum", L"X", 0); g_set.y = ReadF(L"Durum", L"Y", 0);
    g_set.z = ReadF(L"Durum", L"Z", 0); g_set.h = ReadF(L"Durum", L"Yon", 0);
    g_set.health = GetPrivateProfileIntW(L"Durum", L"Can", 200, g_iniPath.c_str());
    g_set.wardX = ReadF(L"Karakter", L"DolapX", g_set.wardX);
    g_set.wardY = ReadF(L"Karakter", L"DolapY", g_set.wardY);
    g_set.wardZ = ReadF(L"Karakter", L"DolapZ", g_set.wardZ);
    g_set.blipColour = GetPrivateProfileIntW(L"Karakter", L"HaritaRengi", 8, g_iniPath.c_str());
    if ((int)GetPrivateProfileIntW(L"Karakter", L"DolapX", -99999, g_iniPath.c_str()) == -99999)
    {
        // older ini: add the new keys so they can be edited
        WriteF(L"Karakter", L"DolapX", g_set.wardX); WriteF(L"Karakter", L"DolapY", g_set.wardY);
        WriteF(L"Karakter", L"DolapZ", g_set.wardZ);
        WritePrivateProfileStringW(L"Karakter", L"HaritaRengi", L"8", g_iniPath.c_str());
    }
}

static void SaveState(Ped ped)
{
    if (!DOES_ENTITY_EXIST(ped) || IS_ENTITY_DEAD(ped)) return;
    Vector3 p = GET_ENTITY_COORDS(ped);
    g_set.x = p.x; g_set.y = p.y; g_set.z = p.z; g_set.h = GET_ENTITY_HEADING(ped);
    g_set.health = GET_ENTITY_HEALTH(ped);
    g_set.hasSaved = true;
    WritePrivateProfileStringW(L"Durum", L"Kayitli", L"1", g_iniPath.c_str());
    WriteF(L"Durum", L"X", g_set.x); WriteF(L"Durum", L"Y", g_set.y);
    WriteF(L"Durum", L"Z", g_set.z); WriteF(L"Durum", L"Yon", g_set.h);
    wchar_t hp[16]; swprintf(hp, 16, L"%d", g_set.health);
    WritePrivateProfileStringW(L"Durum", L"Can", hp, g_iniPath.c_str());
}

// ------------------------------------------------------------------------------------------ home, wardrobe, colour

// Like the story characters, the fourth one has a colour (pink), a home with a map blip and a wardrobe there.
static const int kPink[3] = { 255, 110, 190 };
static const int kSlotColour[4][3] = { { 101, 180, 212 }, { 171, 237, 171 }, { 255, 163, 87 }, { 255, 110, 190 } };

struct Outfit
{
    bool saved = false;
    int comp[12][2] = {};   // drawable, texture for components 0..11
    int prop[3][2] = {};    // drawable (-1 none), texture for props 0 hat, 1 glasses, 2 ears
};
static Outfit g_outfit;

static void LoadOutfit()
{
    g_outfit.saved = GetPrivateProfileIntW(L"Kiyafet", L"Kayitli", 0, g_iniPath.c_str()) != 0;
    for (int i = 0; i < 15; i++)
    {
        wchar_t key[8], buf[32];
        swprintf(key, 8, i < 12 ? L"B%d" : L"A%d", i < 12 ? i : i - 12);
        GetPrivateProfileStringW(L"Kiyafet", key, L"", buf, 32, g_iniPath.c_str());
        int d = i < 12 ? 0 : -1, t = 0;
        if (buf[0]) swscanf(buf, L"%d,%d", &d, &t);
        int *slot = i < 12 ? g_outfit.comp[i] : g_outfit.prop[i - 12];
        slot[0] = d; slot[1] = t;
    }
}

static void SaveOutfit(Ped p)
{
    for (int c = 0; c < 12; c++) { g_outfit.comp[c][0] = GET_PED_DRAWABLE_VARIATION(p, c); g_outfit.comp[c][1] = GET_PED_TEXTURE_VARIATION(p, c); }
    for (int a = 0; a < 3; a++) { g_outfit.prop[a][0] = GET_PED_PROP_INDEX(p, a); g_outfit.prop[a][1] = GET_PED_PROP_TEXTURE_INDEX(p, a); }
    g_outfit.saved = true;
    WritePrivateProfileStringW(L"Kiyafet", L"Kayitli", L"1", g_iniPath.c_str());
    for (int i = 0; i < 15; i++)
    {
        wchar_t key[8], buf[32];
        swprintf(key, 8, i < 12 ? L"B%d" : L"A%d", i < 12 ? i : i - 12);
        const int *slot = i < 12 ? g_outfit.comp[i] : g_outfit.prop[i - 12];
        swprintf(buf, 32, L"%d,%d", slot[0], slot[1]);
        WritePrivateProfileStringW(L"Kiyafet", key, buf, g_iniPath.c_str());
    }
}

// Dresses a freshly created fourth character in the saved outfit (or the model's default one).
static void ApplyOutfit(Ped p)
{
    SET_PED_DEFAULT_COMPONENT_VARIATION(p);
    if (!g_outfit.saved) return;
    for (int c = 0; c < 12; c++)
    {
        int d = g_outfit.comp[c][0], t = g_outfit.comp[c][1];
        if (d >= 0 && d < GET_NUMBER_OF_PED_DRAWABLE_VARIATIONS(p, c) && t >= 0 && t < GET_NUMBER_OF_PED_TEXTURE_VARIATIONS(p, c, d))
            SET_PED_COMPONENT_VARIATION(p, c, d, t, 0);
    }
    for (int a = 0; a < 3; a++)
    {
        int d = g_outfit.prop[a][0], t = g_outfit.prop[a][1];
        if (d < 0 || d >= GET_NUMBER_OF_PED_PROP_DRAWABLE_VARIATIONS(p, a)) CLEAR_PED_PROP(p, a);
        else SET_PED_PROP_INDEX(p, a, d, t < 0 ? 0 : t);
    }
}

// --- wardrobe menu
struct WardrobeRow { const char *name; int id; bool prop; };
static const WardrobeRow kRows[] = {
    { "Saç", 2, false }, { "Üst", 3, false }, { "İç giyim", 8, false }, { "Ceket", 11, false },
    { "Alt", 4, false }, { "Ayakkabı", 6, false }, { "Aksesuar", 7, false }, { "Çanta", 5, false },
    { "Maske", 1, false }, { "Yüz", 0, false }, { "Şapka", 0, true }, { "Gözlük", 1, true }, { "Küpe", 2, true },
};

static bool g_wardrobeOpen = false;
static int g_wardrobeRow = 0;

static int RowCount(Ped p, const WardrobeRow &r)
{
    return r.prop ? GET_NUMBER_OF_PED_PROP_DRAWABLE_VARIATIONS(p, r.id) : GET_NUMBER_OF_PED_DRAWABLE_VARIATIONS(p, r.id);
}
static bool RowUsable(Ped p, const WardrobeRow &r)
{
    int n = RowCount(p, r);
    if (r.prop) return n > 0;
    return n > 1 || (n == 1 && GET_NUMBER_OF_PED_TEXTURE_VARIATIONS(p, r.id, 0) > 1);
}

static void ChangeRow(Ped p, const WardrobeRow &r, int drawableStep, bool nextTexture)
{
    int n = RowCount(p, r);
    if (n <= 0) return;
    if (r.prop)
    {
        int d = GET_PED_PROP_INDEX(p, r.id), t = GET_PED_PROP_TEXTURE_INDEX(p, r.id);
        if (nextTexture) { if (d < 0) return; int nt = GET_NUMBER_OF_PED_PROP_TEXTURE_VARIATIONS(p, r.id, d); t = nt > 0 ? (t + 1) % nt : 0; }
        else { d += drawableStep; if (d < -1) d = n - 1; if (d >= n) d = -1; t = 0; }   // -1 = nothing worn
        if (d < 0) CLEAR_PED_PROP(p, r.id); else SET_PED_PROP_INDEX(p, r.id, d, t);
    }
    else
    {
        int d = GET_PED_DRAWABLE_VARIATION(p, r.id), t = GET_PED_TEXTURE_VARIATION(p, r.id);
        if (nextTexture) { int nt = GET_NUMBER_OF_PED_TEXTURE_VARIATIONS(p, r.id, d); t = nt > 0 ? (t + 1) % nt : 0; }
        else { d = (d + drawableStep + n) % n; t = 0; }
        SET_PED_COMPONENT_VARIATION(p, r.id, d, t, 0);
    }
}

// Tells other plugins (EvdeSilah) that one of our menus disables controls this frame.
static void MarkMenuOpen() { char b[16]; std::snprintf(b, sizeof b, "%lu", GetTickCount()); SetEnvironmentVariableA("DORDUNCU_MENU", b); }

static void DrawWardrobe(Ped p)
{
    MarkMenuOpen();
    // keep the player still and the game's own menus closed while choosing
    for (int c : { 0, 21, 22, 24, 25, 27, 30, 31, 32, 33, 34, 35, 36, 37, 44, 140, 141, 142, 172, 173, 174, 175, 176, 177, 199, 200, 201, 202, 203 })
        DISABLE_CONTROL_ACTION_ONLY(0, c);

    int rows[sizeof kRows / sizeof kRows[0]], count = 0;
    for (int i = 0; i < (int)(sizeof kRows / sizeof kRows[0]); i++) if (RowUsable(p, kRows[i])) rows[count++] = i;
    if (count == 0) { g_wardrobeOpen = false; Notify("Bu modelin değiştirilebilir kıyafeti yok."); return; }
    if (g_wardrobeRow >= count) g_wardrobeRow = count - 1;

    if (IS_DISABLED_CONTROL_JUST_PRESSED(0, 172)) g_wardrobeRow = (g_wardrobeRow + count - 1) % count;   // up
    if (IS_DISABLED_CONTROL_JUST_PRESSED(0, 173)) g_wardrobeRow = (g_wardrobeRow + 1) % count;           // down
    const WardrobeRow &sel = kRows[rows[g_wardrobeRow]];
    if (IS_DISABLED_CONTROL_JUST_PRESSED(0, 174)) ChangeRow(p, sel, -1, false);                         // left
    if (IS_DISABLED_CONTROL_JUST_PRESSED(0, 175)) ChangeRow(p, sel, +1, false);                         // right
    if (IS_DISABLED_CONTROL_JUST_PRESSED(0, 203)) ChangeRow(p, sel, 0, true);                           // space: colour
    if (IS_DISABLED_CONTROL_JUST_PRESSED(0, 201) || IS_DISABLED_CONTROL_JUST_PRESSED(0, 177))           // enter / backspace
    {
        g_wardrobeOpen = false;
        SaveOutfit(p);
        Notify("Kıyafet kaydedildi.");
        return;
    }

    const float x = 0.16f, top = 0.18f, lineH = 0.034f, w = 0.26f;
    DRAW_RECT(x, top - 0.03f, w, 0.05f, kPink[0], kPink[1], kPink[2], 230);
    DrawText("Gardırop", x, top - 0.048f, 0.6f, 255, 255, 255);
    DRAW_RECT(x, top + lineH * count / 2.0f, w, lineH * count + 0.01f, 0, 0, 0, 170);
    for (int i = 0; i < count; i++)
    {
        const WardrobeRow &r = kRows[rows[i]];
        float y = top + lineH * i;
        bool on = i == g_wardrobeRow;
        if (on) DRAW_RECT(x, y + lineH / 2, w, lineH, 255, 255, 255, 220);
        int d = r.prop ? GET_PED_PROP_INDEX(p, r.id) : GET_PED_DRAWABLE_VARIATION(p, r.id);
        int t = r.prop ? GET_PED_PROP_TEXTURE_INDEX(p, r.id) : GET_PED_TEXTURE_VARIATION(p, r.id);
        char line[96];
        if (r.prop && d < 0) std::snprintf(line, sizeof line, "%s   < yok >", r.name);
        else std::snprintf(line, sizeof line, "%s   < %d / %d >  renk %d", r.name, d + 1, RowCount(p, r), t + 1);
        int c = on ? 0 : 255;
        DrawText(line, x, y + 0.004f, 0.36f, c, c, c);
    }
    DrawText("Yukarı/Aşağı: seç   Sol/Sağ: değiştir   Boşluk: renk   Enter: kaydet", x, top + lineH * count + 0.012f, 0.28f, 230, 230, 230);
}

// --- home blip, wardrobe marker and pink player blip while playing the fourth character
static int g_homeBlip = 0;
static bool g_tintedPlayerBlip = false;

static void ShowHelp(const char *text)
{
    Invoke(0x8509B634FBE7DA11, "STRING");      // BEGIN_TEXT_COMMAND_DISPLAY_HELP
    Invoke(0x6C188BE134E074AA, text);
    Invoke(0x238FFE5C7B0498A6, 0, 0, 1, -1);   // END_TEXT_COMMAND_DISPLAY_HELP
}

static void UpdateHome(Ped player, bool isFourth)
{
    if (!isFourth)
    {
        g_wardrobeOpen = false;
        if (g_homeBlip && DOES_BLIP_EXIST(g_homeBlip)) REMOVE_BLIP(&g_homeBlip);
        g_homeBlip = 0;
        if (g_tintedPlayerBlip) { int b = GET_MAIN_PLAYER_BLIP_ID(); if (DOES_BLIP_EXIST(b)) SET_BLIP_COLOUR(b, 0); g_tintedPlayerBlip = false; }
        return;
    }

    if (!g_homeBlip || !DOES_BLIP_EXIST(g_homeBlip))
    {
        g_homeBlip = ADD_BLIP_FOR_COORD(g_set.homeX, g_set.homeY, g_set.homeZ);
        SET_BLIP_SPRITE(g_homeBlip, 40);              // safehouse icon
        SET_BLIP_COLOUR(g_homeBlip, g_set.blipColour);
        SET_BLIP_AS_SHORT_RANGE(g_homeBlip, false);
        char label[96]; std::snprintf(label, sizeof label, "%s'nın evi", g_set.name);
        Invoke(0xF9113A30DE5C6670, "STRING");      // BEGIN_TEXT_COMMAND_SET_BLIP_NAME
        Invoke(0x6C188BE134E074AA, label);
        Invoke(0xBC38B49BCB83BC9B, g_homeBlip);   // END_TEXT_COMMAND_SET_BLIP_NAME
    }
    int pb = GET_MAIN_PLAYER_BLIP_ID();
    if (DOES_BLIP_EXIST(pb)) { SET_BLIP_COLOUR(pb, g_set.blipColour); g_tintedPlayerBlip = true; }

    if (g_wardrobeOpen) { DrawWardrobe(player); return; }

    Vector3 p = GET_ENTITY_COORDS(player);
    float dx = p.x - g_set.wardX, dy = p.y - g_set.wardY, dz = p.z - g_set.wardZ;
    float d2 = dx * dx + dy * dy + dz * dz;
    if (d2 < 30.0f * 30.0f)
        DRAW_MARKER(1, g_set.wardX, g_set.wardY, g_set.wardZ - 0.98f, 0, 0, 0, 0, 0, 0, 0.9f, 0.9f, 0.4f,
                    kPink[0], kPink[1], kPink[2], 140);
    if (d2 < 1.2f * 1.2f && !IS_PED_IN_ANY_VEHICLE(player))
    {
        ShowHelp("~INPUT_CONTEXT~ Gardırobu aç");
        if (IS_DISABLED_CONTROL_JUST_PRESSED(0, 51) || Invoke<BOOL_>(0x580417101DDB492F, 0, 51))   // INPUT_CONTEXT (E)
        {
            g_wardrobeOpen = true;
            g_wardrobeRow = 0;
        }
    }
}

// ------------------------------------------------------------------------------------------ switching

static Hash g_fourthModel;
static Hash g_storyModel[3];          // player_zero, player_one, player_two
static Ped g_leftStory[3] = {};       // Michael / Franklin / Trevor left standing in the world, 0 none
static Ped g_leftFourth = 0;          // the fourth character left standing in the world, 0 none
static int g_farSince[4] = {};        // game time each left-behind ped got too far away (0 = not far); 3 = fourth
static bool g_switching = false;

static bool IsFourth(Ped ped) { return DOES_ENTITY_EXIST(ped) && GET_ENTITY_MODEL(ped) == g_fourthModel; }
static bool Alive(Ped p) { return p != 0 && DOES_ENTITY_EXIST(p) && !IS_ENTITY_DEAD(p); }

static int StorySlotOf(Ped p)
{
    if (!DOES_ENTITY_EXIST(p)) return -1;
    Hash m = GET_ENTITY_MODEL(p);
    for (int i = 0; i < 3; i++) if (g_storyModel[i] == m) return i;
    return -1;
}

static const char *BlockReason()
{
    Player pl = PLAYER_ID();
    if (!IS_PLAYER_PLAYING(pl) || IS_PLAYER_DEAD(pl)) return "Şu an karakter değiştirilemez.";
    if (GET_MISSION_FLAG()) return "Görev sırasında karakter değiştirilemez.";
    if (IS_CUTSCENE_PLAYING()) return "Ara sahne sırasında karakter değiştirilemez.";
    if (GET_PLAYER_WANTED_LEVEL(pl) > 0) return "Aranırken karakter değiştirilemez.";
    if (!IS_PLAYER_CONTROL_ON(pl)) return "Şu an karakter değiştirilemez.";
    if (IS_PLAYER_SWITCH_IN_PROGRESS()) return "Karakter değişimi zaten sürüyor.";
    return nullptr;
}

static bool LoadModel(Hash m)
{
    if (!IS_MODEL_IN_CDIMAGE(m)) return false;
    REQUEST_MODEL(m);
    int until = GET_GAME_TIMER() + 10000;
    while (!HAS_MODEL_LOADED(m))
    {
        if (GET_GAME_TIMER() > until) return false;
        WAIT(0);
    }
    return true;
}

// Moves the player into "to" with the game's sky-camera switch (falls back to a screen fade).
static void SwitchPlayerTo(Ped from, Ped to)
{
    CLEAR_PED_TASKS(to);   // drop the AI task (wandering) the ped had while left behind
    FREEZE_ENTITY_POSITION(to, true);
    START_PLAYER_SWITCH(from, to, 0, g_set.switchType);
    int start = GET_GAME_TIMER();
    bool started = false;
    while (GET_GAME_TIMER() - start < 1500) { if (IS_PLAYER_SWITCH_IN_PROGRESS()) { started = true; break; } WAIT(0); }

    if (started)
    {
        // change the ped while the camera is up in the sky, before it descends onto the target
        int until = GET_GAME_TIMER() + 20000;
        while (IS_PLAYER_SWITCH_IN_PROGRESS() && GET_PLAYER_SWITCH_STATE() < 8 && GET_GAME_TIMER() < until) WAIT(0);
        CHANGE_PLAYER_PED(PLAYER_ID(), to);
        FREEZE_ENTITY_POSITION(to, false);
        until = GET_GAME_TIMER() + 20000;
        while (IS_PLAYER_SWITCH_IN_PROGRESS() && GET_GAME_TIMER() < until) WAIT(0);
    }
    else
    {
        DO_SCREEN_FADE_OUT(500);
        while (!IS_SCREEN_FADED_OUT()) WAIT(0);
        CHANGE_PLAYER_PED(PLAYER_ID(), to);
        FREEZE_ENTITY_POSITION(to, false);
        WAIT(300);
        DO_SCREEN_FADE_IN(800);
    }
    if (PLAYER_PED_ID() != to) FREEZE_ENTITY_POSITION(to, false);
}

// The ped we just switched away from stays in the world as an ordinary AI ped: visible, solid, walking about.
static void GiveLeftBehindTask(Ped p)
{
    if (!Alive(p)) return;
    FREEZE_ENTITY_POSITION(p, false);
    SET_ENTITY_VISIBLE(p, true);
    SET_ENTITY_COLLISION(p, true);
    SET_ENTITY_INVINCIBLE(p, false);
    CLEAR_PED_TASKS(p);
    if (IS_PED_IN_ANY_VEHICLE(p))
    {
        int veh = GET_VEHICLE_PED_IS_IN(p);
        if (g_set.leftBehavior != 0 && GET_PED_IN_VEHICLE_SEAT(veh, -1) == p) TASK_VEHICLE_DRIVE_WANDER(p, veh, 15.0f, 786603);
    }
    else if (g_set.leftBehavior != 0) TASK_WANDER_STANDARD(p);
    else TASK_STAND_STILL(p, -1);
}

// Hands a left-behind ped back to the game (it despawns on its own once out of sight) and forgets it.
static void Release(Ped &p)
{
    if (p != 0 && DOES_ENTITY_EXIST(p) && p != PLAYER_PED_ID()) { Ped q = p; SET_PED_AS_NO_LONGER_NEEDED(&q); }
    p = 0;
}

// Remembers "from" as left behind (if it is a story character or the fourth one) and sets it walking.
static void LeaveBehind(Ped from)
{
    if (!Alive(from)) return;
    if (IsFourth(from)) { g_leftFourth = from; g_farSince[3] = 0; }
    else
    {
        int slot = StorySlotOf(from);
        if (slot < 0) return;     // some other model (e.g. from a trainer): leave it to the game
        if (g_leftStory[slot] != 0 && g_leftStory[slot] != from) Release(g_leftStory[slot]);
        g_leftStory[slot] = from;
        g_farSince[slot] = 0;
    }
    GiveLeftBehindTask(from);
}

static void SwitchToFourth()
{
    if (const char *why = BlockReason()) { Notify(why); return; }
    Ped from = PLAYER_PED_ID();
    Ped fourth = 0;
    bool created = false;

    if (Alive(g_leftFourth) && g_leftFourth != from)
    {
        fourth = g_leftFourth;   // she is still out there: go to her
    }
    else
    {
        g_leftFourth = 0;
        if (!LoadModel(g_fourthModel)) { Notify("Dördüncü karakterin modeli bulunamadı (DorduncuKarakter.ini → Model)."); return; }
        float x = g_set.hasSaved ? g_set.x : g_set.homeX, y = g_set.hasSaved ? g_set.y : g_set.homeY;
        float z = g_set.hasSaved ? g_set.z : g_set.homeZ, h = g_set.hasSaved ? g_set.h : g_set.homeH;
        REQUEST_COLLISION_AT_COORD(x, y, z);
        fourth = CREATE_PED(26, g_fourthModel, x, y, z, h);
        SET_MODEL_AS_NO_LONGER_NEEDED(g_fourthModel);
        if (!DOES_ENTITY_EXIST(fourth)) { Notify("Dördüncü karakter oluşturulamadı."); return; }
        SET_ENTITY_AS_MISSION_ENTITY(fourth);
        ApplyOutfit(fourth);
        if (g_set.hasSaved && g_set.health > 100) SET_ENTITY_HEALTH(fourth, g_set.health);
        created = true;
    }
    g_switching = true;

    // the character we leave stays where he is; keep him from being cleaned up while we track him
    SET_ENTITY_AS_MISSION_ENTITY(from);
    SwitchPlayerTo(from, fourth);
    if (PLAYER_PED_ID() == fourth)
    {
        if (fourth == g_leftFourth) g_leftFourth = 0;
        LeaveBehind(from);
        Log("%s karakterine geçildi (%s)", g_set.name, created ? "yeni" : "dünyadaki");
        char msg[128];
        std::snprintf(msg, sizeof msg, "%s olarak oynuyorsunuz. Geri dönmek için tekerlekten bir karakter seçin.", g_set.name);
        Notify(msg);
    }
    else
    {
        if (created) DELETE_ENTITY(&fourth);
        else GiveLeftBehindTask(fourth);
        Notify("Karakter değiştirilemedi.");
    }
    g_switching = false;
}

// ------------------------------------------------------------------------------------------ main loop

// The wheel picks a slot by the direction of the mouse / right stick while the wheel button is held:
// Michael left, Franklin top... and GTA Online at the bottom. The direction is tracked here; when the wheel
// is let go pointing down, the fourth character is chosen instead of GTA Online.
struct WheelTracker
{
    bool held = false;
    bool releasedOther = false;   // set when the wheel was let go towards another slot
    int releasedSlot = -1;        // slot the wheel was let go on (see Aimed), -1 none
    float x = 0, y = 0;

    // slots like the game's wheel: 0 Michael (left), 1 Franklin (top), 2 Trevor (right), 3 fourth (bottom)
    int Aimed() const
    {
        if (std::sqrt(x * x + y * y) < 0.35f) return -1;
        if (std::fabs(x) > std::fabs(y)) return x < 0 ? 0 : 2;
        return y < 0 ? 1 : 3;
    }   // accumulated mouse direction, or the stick position (screen axes: +x right, +y down)

    // returns true on the frame the wheel is released towards the bottom slot
    bool Update()
    {
        bool down = IS_DISABLED_CONTROL_PRESSED(0, INPUT_CHARACTER_WHEEL);
        if (down && !held) { held = true; x = y = 0; }
        if (!held) return false;

        float sx = GET_DISABLED_CONTROL_NORMAL(0, INPUT_SCRIPT_RIGHT_AXIS_X), sy = GET_DISABLED_CONTROL_NORMAL(0, INPUT_SCRIPT_RIGHT_AXIS_Y);
        if (std::sqrt(sx * sx + sy * sy) > 0.5f) { x = sx; y = sy; }
        else
        {
            x += GET_DISABLED_CONTROL_UNBOUND_NORMAL(0, INPUT_LOOK_LR);
            y += GET_DISABLED_CONTROL_UNBOUND_NORMAL(0, INPUT_LOOK_UD);
            float len = std::sqrt(x * x + y * y);
            if (len > 1.5f) { x = x / len * 1.5f; y = y / len * 1.5f; }   // behaves like a cursor held on the rim
        }

        bool bottom = y > 0.35f && y > std::fabs(x) * 1.2f;
        if (bottom)
        {
            // keep the game from acting on the release while the bottom (Online) slot is aimed at
            DISABLE_CONTROL_ACTION_ONLY(0, INPUT_SELECT_CHARACTER_MULTIPLAYER);
        }
        if (!down)
        {
            held = false;
            Log("tekerlek bırakıldı: x=%.2f y=%.2f → %s", x, y, bottom ? "4. slot" : "başka slot");
            releasedOther = !bottom && std::sqrt(x * x + y * y) > 0.35f;
            releasedSlot = Aimed();
            return bottom;
        }
        return false;
    }
};

// ------------------------------------------------------------------------------------------ own wheel

// The game's wheel only opens for Michael, Franklin and Trevor. While playing the fourth character this
// draws a wheel of our own with the same layout and the phone contact portraits.
static const char *const kSlotTex[4] = { "CHAR_MICHAEL", "CHAR_FRANKLIN", "CHAR_TREVOR", "CHAR_AMANDA" };
static const char *const kSlotName[3] = { "Michael", "Franklin", "Trevor" };
static const char *const kSlotModel[3] = { "player_zero", "player_one", "player_two" };
// where a story character appears if he is not the one we came from (their safehouses)
static const float kSafehouse[3][4] = {
    { -813.6f, 179.5f, 72.2f, 110.0f },   // Michael, Rockford Hills
    { 7.9f, 548.3f, 175.9f, 150.0f },     // Franklin, Vinewood Hills
    { 1974.0f, 3819.6f, 33.4f, 30.0f },   // Trevor, Sandy Shores
};

static void DrawWheel(int aimed)
{
    MarkMenuOpen();
    HIDE_HUD_AND_RADAR_THIS_FRAME();
    for (int c : { (int)INPUT_LOOK_LR, (int)INPUT_LOOK_UD, 24, 25, 37, 140, 141, 142 }) DISABLE_CONTROL_ACTION_ONLY(0, c); // look, attack, weapon wheel, melee
    DRAW_RECT(0.5f, 0.5f, 1.0f, 1.0f, 0, 0, 0, 110);

    float aspect = GET_ASPECT_RATIO();
    if (aspect < 0.5f) aspect = 16.0f / 9.0f;
    const float r = 0.17f, size = 0.11f;
    const float dx[4] = { -1, 0, 1, 0 }, dy[4] = { 0, -1, 0, 1 };
    for (int i = 0; i < 4; i++)
    {
        float cx = 0.5f + dx[i] * r / aspect, cy = 0.5f + dy[i] * r;
        bool sel = i == aimed;
        float w = (sel ? size * 1.12f : size) / aspect, h = sel ? size * 1.12f : size;
        const int *col = kSlotColour[i];
        DRAW_RECT(cx, cy, w + (sel ? 0.012f : 0.005f) / aspect, h + (sel ? 0.012f : 0.005f), col[0], col[1], col[2], sel ? 255 : 150);
        DRAW_RECT(cx, cy, w, h, 20, 20, 20, 220);
        if (!HAS_STREAMED_TEXTURE_DICT_LOADED(kSlotTex[i])) REQUEST_STREAMED_TEXTURE_DICT(kSlotTex[i]);
        else DRAW_SPRITE(kSlotTex[i], kSlotTex[i], cx, cy, w * 0.94f, h * 0.94f, sel ? 255 : 170);
        const char *label = i < 3 ? kSlotName[i] : g_set.name;
        DrawText(label, cx, cy + h / 2 + 0.006f, 0.42f, col[0], col[1], col[2]);
    }
}

// From the fourth character to a story character: to him where he was left, or a fresh one at his safehouse.
static void SwitchToStory(int slot)
{
    if (const char *why = BlockReason()) { Notify(why); return; }
    Ped fourth = PLAYER_PED_ID();
    Ped story = 0;
    bool created = false;
    Hash model = g_storyModel[slot];

    if (Alive(g_leftStory[slot]) && g_leftStory[slot] != fourth) story = g_leftStory[slot];
    else
    {
        g_leftStory[slot] = 0;
        if (!LoadModel(model)) { Notify("Karakter modeli yüklenemedi."); return; }
        const float *p = kSafehouse[slot];
        REQUEST_COLLISION_AT_COORD(p[0], p[1], p[2]);
        story = CREATE_PED(26, model, p[0], p[1], p[2], p[3]);
        SET_MODEL_AS_NO_LONGER_NEEDED(model);
        if (!DOES_ENTITY_EXIST(story)) { Notify("Karakter oluşturulamadı."); return; }
        SET_ENTITY_AS_MISSION_ENTITY(story);
        SET_PED_DEFAULT_COMPONENT_VARIATION(story);
        created = true;
    }
    g_switching = true;
    SaveState(fourth);
    SET_ENTITY_AS_MISSION_ENTITY(fourth);
    SwitchPlayerTo(fourth, story);
    if (PLAYER_PED_ID() == story)
    {
        if (story == g_leftStory[slot]) g_leftStory[slot] = 0;
        LeaveBehind(fourth);
        Log("%s karakterine geçildi (%s)", kSlotName[slot], created ? "güvenli ev" : "dünyadaki");
    }
    else
    {
        if (created) DELETE_ENTITY(&story);
        else GiveLeftBehindTask(story);
        Notify("Karakter değiştirilemedi.");
    }
    g_switching = false;
}

// Looks after the left-behind peds: forgets dead / vanished ones, saves the fourth character's spot, and hands
// back to the game the ones that stayed far away for a while.
static void UpdateLeftBehind(Ped player)
{
    static int lastCheck = 0, lastSave = 0;
    int now = GET_GAME_TIMER();
    if (now - lastCheck < 1000) return;
    lastCheck = now;

    Vector3 pp = GET_ENTITY_COORDS(player);
    int playerSlot = StorySlotOf(player);
    for (int i = 0; i < 4; i++)
    {
        Ped &p = i < 3 ? g_leftStory[i] : g_leftFourth;
        if (p == 0) continue;
        if (p == player) { p = 0; continue; }    // we are playing as this one now
        if (!DOES_ENTITY_EXIST(p)) { p = 0; continue; }
        if (IS_ENTITY_DEAD(p))
        {
            if (i == 3) { g_set.hasSaved = false; WritePrivateProfileStringW(L"Durum", L"Kayitli", L"0", g_iniPath.c_str()); }
            Log("bırakılan karakter öldü (%d)", i);
            Release(p);
            continue;
        }
        if (i < 3 && i == playerSlot)
        {
            // the game switched to this character by itself (its own wheel or a mission): no second copy
            Log("çift karakter siliniyor (%d)", i);
            Ped q = p; DELETE_ENTITY(&q); p = 0;
            continue;
        }
        Vector3 e = GET_ENTITY_COORDS(p);
        float dx = e.x - pp.x, dy = e.y - pp.y, dz = e.z - pp.z;
        bool tooFar = dx * dx + dy * dy + dz * dz > g_set.releaseDistance * g_set.releaseDistance;
        if (!tooFar) { g_farSince[i] = 0; continue; }
        if (g_farSince[i] == 0) { g_farSince[i] = now; continue; }
        if (now - g_farSince[i] > 15000)
        {
            if (i == 3) SaveState(p);   // she reappears here next time
            Log("bırakılan karakter uzakta kaldı, oyuna bırakıldı (%d)", i);
            Release(p);
            g_farSince[i] = 0;
        }
    }
    if (Alive(g_leftFourth) && now - lastSave > 5000) { SaveState(g_leftFourth); lastSave = now; }
}

static void ScriptMain()
{
    LoadSettings();
    g_fourthModel = GET_HASH_KEY(g_set.model);
    for (int i = 0; i < 3; i++) g_storyModel[i] = GET_HASH_KEY(kSlotModel[i]);
    LoadOutfit();
    Log("başladı, karakter %s (%s)", g_set.name, g_set.model);
    WheelTracker wheel;
    int lastSave = 0;
    bool wheelOpen = false;
    Ped lastPlayer = PLAYER_PED_ID();

    while (true)
    {
        Ped player = PLAYER_PED_ID();
        bool isFourth = IsFourth(player);
        bool fourthSlot = wheel.Update();
        if (wheelOpen && !isFourth) { wheelOpen = false; SET_TIME_SCALE(1.0f); }

        // the player changed without us (the game's own switch, a trainer...): if that left the fourth
        // character behind, keep her in the world like our own switches do
        if (!g_switching && player != lastPlayer && IsFourth(lastPlayer) && Alive(lastPlayer))
        {
            SET_ENTITY_AS_MISSION_ENTITY(lastPlayer);
            LeaveBehind(lastPlayer);
        }

        if (!g_switching)
        {
            if (!isFourth && fourthSlot)
            {
                // if the game started going to GTA Online anyway, give it a moment to show and back out
                WAIT(100);
                Log("4. slot seçildi, menü açık mı: %d", IS_PAUSE_MENU_ACTIVE() ? 1 : 0);
                SwitchToFourth();
            }
            else if (isFourth)
            {
                // the game's wheel does not open for the fourth character: show ours instead
                if (wheel.held && !g_wardrobeOpen)
                {
                    if (!wheelOpen) { wheelOpen = true; SET_TIME_SCALE(0.25f); }
                    DrawWheel(wheel.Aimed());
                }
                else if (wheelOpen)
                {
                    wheelOpen = false;
                    SET_TIME_SCALE(1.0f);
                    int slot = wheel.releasedSlot;
                    wheel.releasedSlot = -1;
                    wheel.releasedOther = false;
                    if (slot >= 0 && slot < 3) SwitchToStory(slot);
                }
                if (GET_GAME_TIMER() - lastSave > 5000) { SaveState(PLAYER_PED_ID()); lastSave = GET_GAME_TIMER(); }
            }
            UpdateLeftBehind(PLAYER_PED_ID());
        }
        if (!g_switching && !wheelOpen) UpdateHome(PLAYER_PED_ID(), IsFourth(PLAYER_PED_ID()));
        lastPlayer = PLAYER_PED_ID();
        WAIT(0);
    }
}

BOOL APIENTRY DllMain(HMODULE module, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        g_module = module;
        if (LoadScriptHook()) pScriptRegister(module, ScriptMain);
    }
    else if (reason == DLL_PROCESS_DETACH)
    {
        if (pScriptUnregister) pScriptUnregister(module);
    }
    return TRUE;
}
