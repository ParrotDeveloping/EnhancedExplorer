// Gta6Tarzi — a Script Hook V plugin for GTA V (Legacy and Enhanced), story mode.
//
// GTA VI-style street life:
//   * Witness-based police: crimes give no stars by themselves. Someone has to see it and phone the police
//     (or a cop has to see it). The caller stops to make the call; scare or stop them and nobody reports you.
//   * Plate recognition: a car that was reported (stolen, used in a crime, or the car you escaped in) is
//     recognised by cops for a few minutes. Switching cars out of sight while wanted shakes the police off.
//   * Surrender: hands up at 1-3 stars; if a cop reaches you, you pay a fine instead of getting shot.
//   * NPC reactions: hands up / run / fight back when aimed at, panic at gunshots, bystanders film you.
//   * Car theft: parked cars are often locked with alarms and must be hotwired; smash the window (loud) or
//     pick the lock quietly. Owners report stolen cars after a while.
// Settings: Gta6Tarzi.ini next to the game exe (created on first start). Log: Gta6Tarzi.log.
//
// Built with MinGW; Script Hook V functions are looked up at runtime by their exported names, so no SDK is needed.
// Native hashes checked against alloc8or's NativeDB (29.11.2026).

#include <windows.h>
#include <cstdint>
#include <cstring>
#include <cstdio>
#include <cstdarg>
#include <cstdlib>
#include <cmath>
#include <string>
#include <map>
#include <set>
#include <vector>
#include <type_traits>
#include <algorithm>

// ------------------------------------------------------------------------------------------ Script Hook V

using FnScriptRegister = void (*)(HMODULE, void (*)());
using FnScriptUnregister = void (*)(HMODULE);
using FnScriptWait = void (*)(DWORD);
using FnNativeInit = void (*)(uint64_t);
using FnNativePush64 = void (*)(uint64_t);
using FnNativeCall = uint64_t *(*)();
using FnWorldGetAll = int (*)(int *, int);

static FnScriptRegister pScriptRegister;
static FnScriptUnregister pScriptUnregister;
static FnScriptWait pScriptWait;
static FnNativeInit pNativeInit;
static FnNativePush64 pNativePush64;
static FnNativeCall pNativeCall;
static FnWorldGetAll pWorldGetAllPeds;
static FnWorldGetAll pWorldGetAllVehicles;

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
    pWorldGetAllPeds = (FnWorldGetAll)GetProcAddress(shv, "?worldGetAllPeds@@YAHPEAHH@Z");
    pWorldGetAllVehicles = (FnWorldGetAll)GetProcAddress(shv, "?worldGetAllVehicles@@YAHPEAHH@Z");
    return pScriptRegister && pScriptUnregister && pScriptWait && pNativeInit && pNativePush64 && pNativeCall;
}

template <typename T> static void Push(T value)
{
    static_assert(sizeof(T) <= sizeof(uint64_t), "native argument too large");
    static_assert(!std::is_same_v<T, double>, "pass float, not double, to natives");
    uint64_t v = 0;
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
using Ped = int; using Player = int; using Vehicle = int; using Entity = int; using Blip = int;
using Hash = uint32_t; using BOOL_ = int;
static int B(bool b) { return b ? 1 : 0; }

// natives (hashes and parameters checked against alloc8or's NativeDB)
static Ped PLAYER_PED_ID() { return Invoke<Ped>(0xD80958FC74E988A6); }
static Player PLAYER_ID() { return Invoke<Player>(0x4F8644AF03D0E0D6); }
static Hash GET_HASH_KEY(const char *s) { return Invoke<Hash>(0xD24D37CC275948CC, s); }
static int GET_GAME_TIMER() { return Invoke<int>(0x9CD27B0045628463); }
static bool GET_MISSION_FLAG() { return Invoke<BOOL_>(0xA33CDCCDA663159E) != 0; }
static bool IS_CUTSCENE_PLAYING() { return Invoke<BOOL_>(0xD3C2E180A40F031E) != 0; }
static bool IS_PLAYER_PLAYING(Player p) { return Invoke<BOOL_>(0x5E9564D8246B909A, p) != 0; }
static bool IS_PLAYER_DEAD(Player p) { return Invoke<BOOL_>(0x424D4687FA1E5652, p) != 0; }
static bool IS_PAUSE_MENU_ACTIVE() { return Invoke<BOOL_>(0xB0034A223497FFCB) != 0; }
static bool IS_PLAYER_SWITCH_IN_PROGRESS() { return Invoke<BOOL_>(0xD9D2CFFF49FAB35F) != 0; }
static int GET_CLOCK_HOURS() { return Invoke<int>(0x25223CA6B4D20B7F); }

// entity
static bool DOES_ENTITY_EXIST(Entity e) { return Invoke<BOOL_>(0x7239B21A38F536BA, e) != 0; }
static bool IS_ENTITY_DEAD(Entity e) { return Invoke<BOOL_>(0x5F9532F3B5CC2551, e, 0) != 0; }
static Vector3 GET_ENTITY_COORDS(Entity e) { return Invoke<Vector3>(0x3FEF770D40960D5A, e, 1); }
static Hash GET_ENTITY_MODEL(Entity e) { return Invoke<Hash>(0x9F47B058362C84B5, e); }

static bool HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY(Entity a, Entity b) { return Invoke<BOOL_>(0xC86D67D52A707CF8, a, b, 1) != 0; }
static void CLEAR_ENTITY_LAST_DAMAGE_ENTITY(Entity e) { Invoke(0xA72CD9CA74A5ECBA, e); }
static bool HAS_ENTITY_CLEAR_LOS_TO_ENTITY(Entity a, Entity b) { return Invoke<BOOL_>(0xFCDFF7B72D23A1AC, a, b, 17) != 0; }
static bool IS_ENTITY_A_MISSION_ENTITY(Entity e) { return Invoke<BOOL_>(0x0A7B270912999B3C, e) != 0; }

// player / wanted
static int GET_PLAYER_WANTED_LEVEL(Player p) { return Invoke<int>(0xE28E54788CE8F12D, p); }
static void SET_PLAYER_WANTED_LEVEL(Player p, int lvl) { Invoke(0x39FF19C64EF7DA5B, p, lvl, 0); }
static void SET_PLAYER_WANTED_LEVEL_NOW(Player p) { Invoke(0xE0A7D1E497FFCD6F, p, 0); }
static void SET_WANTED_LEVEL_MULTIPLIER(float m) { Invoke(0x020E5F00CDA207BA, m); }
static void SET_PLAYER_WANTED_CENTRE_POSITION(Player p, float x, float y, float z) { Invoke(0x520E541A97A13354, p, x, y, z); }
static bool ARE_PLAYER_STARS_GREYED_OUT(Player p) { return Invoke<BOOL_>(0x0A6EB355EE14A2DB, p) != 0; }
static bool IS_PLAYER_FREE_AIMING(Player p) { return Invoke<BOOL_>(0x2E397FD2ECD37C87, p) != 0; }
static Entity GET_ENTITY_PLAYER_IS_FREE_AIMING_AT(Player p) { Entity e = 0; return Invoke<BOOL_>(0x2975C866E6713290, p, &e) ? e : 0; }
static void SET_PLAYER_CONTROL(Player p, bool on) { Invoke(0x8D32347D6D4C40A2, p, B(on), 0); }

// ped
static bool IS_PED_A_PLAYER(Ped p) { return Invoke<BOOL_>(0x12534C348C6CB68B, p) != 0; }
static bool IS_PED_HUMAN(Ped p) { return Invoke<BOOL_>(0xB980061DA992779D, p) != 0; }
static int GET_PED_TYPE(Ped p) { return Invoke<int>(0xFF059E1E4C01E63C, p); }
static bool IS_PED_INJURED(Ped p) { return Invoke<BOOL_>(0x84A2DD9AC37C35C1, p) != 0; }
static bool IS_PED_DEAD_OR_DYING(Ped p) { return Invoke<BOOL_>(0x3317DEDB88C95038, p, 1) != 0; }
static bool IS_PED_IN_ANY_VEHICLE(Ped p) { return Invoke<BOOL_>(0x997ABD671D25CA0B, p, 0) != 0; }
static bool IS_PED_ON_FOOT(Ped p) { return Invoke<BOOL_>(0x01FEE67DB37F59B2, p) != 0; }
static Vehicle GET_VEHICLE_PED_IS_IN(Ped p) { return Invoke<Vehicle>(0x9A9112A0FE9A4713, p, 0); }
static Vehicle GET_VEHICLE_PED_IS_TRYING_TO_ENTER(Ped p) { return Invoke<Vehicle>(0x814FA8BE5449445D, p); }
static bool IS_PED_TRYING_TO_ENTER_A_LOCKED_VEHICLE(Ped p) { return Invoke<BOOL_>(0x44D28D5DDFE5F68C, p) != 0; }
static bool IS_PED_JACKING(Ped p) { return Invoke<BOOL_>(0x4AE4FF911DFB61DA, p) != 0; }
static bool IS_PED_SHOOTING(Ped p) { return Invoke<BOOL_>(0x34616828CD07F1A1, p) != 0; }
static bool IS_PED_ARMED(Ped p, int flags) { return Invoke<BOOL_>(0x475768A975D5AD17, p, flags) != 0; }
static bool IS_PED_FLEEING(Ped p) { return Invoke<BOOL_>(0xBBCCE00B381F8482, p) != 0; }
static bool IS_PED_IN_COMBAT(Ped p, Ped t) { return Invoke<BOOL_>(0x4859F1FC66A6278E, p, t) != 0; }
static bool IS_PED_FACING_PED(Ped p, Ped o, float a) { return Invoke<BOOL_>(0xD71649DB0A545AA3, p, o, a) != 0; }
static bool IS_PED_GETTING_INTO_A_VEHICLE(Ped p) { return Invoke<BOOL_>(0xBB062B2B5722478E, p) != 0; }
static Ped GET_PED_IN_VEHICLE_SEAT(Vehicle v, int seat) { return Invoke<Ped>(0xBB40DD2270B65366, v, seat, 0); }
static void SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(Ped p, bool on) { Invoke(0x9F8AA94D6D97DBF4, p, B(on)); }
static void SET_PED_KEEP_TASK(Ped p, bool on) { Invoke(0x971D38760FBC02EF, p, B(on)); }
static void SET_PED_COMBAT_ATTRIBUTES(Ped p, int id, bool on) { Invoke(0x9F7794730795E019, p, id, B(on)); }
static void PLAY_SPEECH(Ped p, const char *name) { Invoke(0x8E04FEDD28D42462, p, name, "SPEECH_PARAMS_FORCE_SHOUTED", 0); }

// tasks
static void CLEAR_PED_TASKS(Ped p) { Invoke(0xE1EF3C1216AFF2CD, p); }

static void TASK_SMART_FLEE_PED(Ped p, Ped from, float dist, int time) { Invoke(0x22B0D0E37CCB840D, p, from, dist, time, 0, 0); }
static void TASK_HANDS_UP(Ped p, int ms, Ped facing) { Invoke(0xF2EAB31979A7F910, p, ms, facing, -1, 0); }
static void TASK_COWER(Ped p, int ms) { Invoke(0x3EB1FE9E8E908E15, p, ms); }
static void TASK_START_SCENARIO_IN_PLACE(Ped p, const char *s) { Invoke(0x142A02425FF02BD9, p, s, 0, 1); }
static void TASK_TURN_PED_TO_FACE_ENTITY(Ped p, Entity e, int ms) { Invoke(0x5AD23D40115353AC, p, e, ms); }
static void TASK_COMBAT_PED(Ped p, Ped t) { Invoke(0xF166E48407BAC484, p, t, 0, 16); }
static void TASK_PLAY_ANIM(Ped p, const char *dict, const char *anim, int ms, int flag)
{ Invoke(0xEA47FE3719165B94, p, dict, anim, 8.0f, -8.0f, ms, flag, 0.0f, 0, 0, 0); }
static void STOP_ANIM_TASK(Ped p, const char *dict, const char *anim) { Invoke(0x97FF36A1D40EA00A, p, dict, anim, 3.0f); }
static void REQUEST_ANIM_DICT(const char *d) { Invoke(0xD3BD40951412FEF6, d); }
static bool HAS_ANIM_DICT_LOADED(const char *d) { return Invoke<BOOL_>(0xD031A9162D01088C, d) != 0; }

// vehicle
static int GET_VEHICLE_DOOR_LOCK_STATUS(Vehicle v) { return Invoke<int>(0x25BC98A59C2EA962, v); }
static void SET_VEHICLE_DOORS_LOCKED(Vehicle v, int s) { Invoke(0xB664292EAECF7FA6, v, s); }
static void SET_VEHICLE_ALARM(Vehicle v, bool on) { Invoke(0xCDE5E70C1DDB954C, v, B(on)); }
static void START_VEHICLE_ALARM(Vehicle v) { Invoke(0xB8FF7AB45305C345, v); }
static void SET_VEHICLE_NEEDS_TO_BE_HOTWIRED(Vehicle v, bool on) { Invoke(0xFBA550EA44404EE6, v, B(on)); }
static void SET_VEHICLE_IS_STOLEN(Vehicle v, bool on) { Invoke(0x67B2C79AA7FF5738, v, B(on)); }
static int GET_VEHICLE_CLASS(Vehicle v) { return Invoke<int>(0x29439776AAA00A62, v); }
static const char *GET_VEHICLE_NUMBER_PLATE_TEXT(Vehicle v) { return Invoke<const char *>(0x7CE1CCB9B293020E, v); }

// hud
static void SET_TEXT_FONT(int f) { Invoke(0x66E0276CC5F6B9DA, f); }
static void SET_TEXT_SCALE(float s) { Invoke(0x07C837F9A01C34C9, s, s); }
static void SET_TEXT_COLOUR(int r, int g, int b, int a) { Invoke(0xBE6B23FFA53FB442, r, g, b, a); }
static void SET_TEXT_OUTLINE() { Invoke(0x2513DFB0FB8400FE); }
static void SET_TEXT_CENTRE(bool on) { Invoke(0xC02F4DBFB51D988B, B(on)); }
static void BEGIN_TEXT_COMMAND_DISPLAY_TEXT(const char *t) { Invoke(0x25FBB336DF1804CB, t); }
static void END_TEXT_COMMAND_DISPLAY_TEXT(float x, float y) { Invoke(0xCD015E5BB0D96A57, x, y, 0); }
static void ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME(const char *t) { Invoke(0x6C188BE134E074AA, t); }
static void BEGIN_TEXT_COMMAND_THEFEED_POST(const char *t) { Invoke(0x202709F4C58A0424, t); }
static void END_TEXT_COMMAND_THEFEED_POST_TICKER() { Invoke<int>(0x2ED7843F8F801023, 0, 1); }
static void BEGIN_TEXT_COMMAND_DISPLAY_HELP(const char *t) { Invoke(0x8509B634FBE7DA11, t); }
static void END_TEXT_COMMAND_DISPLAY_HELP() { Invoke(0x238FFE5C7B0498A6, 0, 0, 0, -1); }
static void DRAW_RECT(float x, float y, float w, float h, int r, int g, int b, int a) { Invoke(0x3A618A217E5154F0, x, y, w, h, r, g, b, a, 0); }
static void DRAW_MARKER_ABOVE(const Vector3 &p, int r, int g, int b)
{
    Invoke(0x28477EC23D892089, 0, p.x, p.y, p.z + 1.25f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.3f, 0.3f, 0.3f,
           r, g, b, 200, 1, 1, 2, 0, (const char *)nullptr, (const char *)nullptr, 0);
}
static Blip ADD_BLIP_FOR_ENTITY(Entity e) { return Invoke<Blip>(0x5CDE92C702A8FCE7, e); }
static void SET_BLIP_COLOUR(Blip b, int c) { Invoke(0x03D7FB09E75D6B7E, b, c); }
static void SET_BLIP_SCALE(Blip b, float s) { Invoke(0xD38744167B2FA257, b, s); }
static bool DOES_BLIP_EXIST(Blip b) { return Invoke<BOOL_>(0xA6DB27D19ECBB7DA, b) != 0; }
static void REMOVE_BLIP(Blip *b) { Invoke(0x86A652570E5F25DD, b); }
static void DO_SCREEN_FADE_OUT(int ms) { Invoke(0x891B5B39AC6302AF, ms); }
static void DO_SCREEN_FADE_IN(int ms) { Invoke(0xD4E8E24955024033, ms); }

// stats
static bool STAT_GET_INT(Hash h, int *out) { return Invoke<BOOL_>(0x767FBC2AC802EF3D, h, out, -1) != 0; }
static void STAT_SET_INT(Hash h, int v) { Invoke<BOOL_>(0xB3271D7AB655B441, h, v, 1); }

// ------------------------------------------------------------------------------------------ helpers

static std::wstring GameDir()
{
    wchar_t p[MAX_PATH]; GetModuleFileNameW(nullptr, p, MAX_PATH);
    std::wstring s = p; return s.substr(0, s.find_last_of(L'\\'));
}

static void Log(const char *fmt, ...)
{
    static std::wstring path;
    if (path.empty()) { path = GameDir() + L"\\Gta6Tarzi.log"; _wremove(path.c_str()); }
    FILE *f = _wfopen(path.c_str(), L"a");
    if (!f) return;
    SYSTEMTIME st; GetLocalTime(&st);
    fprintf(f, "[%02d:%02d:%02d] ", st.wHour, st.wMinute, st.wSecond);
    va_list a; va_start(a, fmt); vfprintf(f, fmt, a); va_end(a);
    fputc('\n', f); fclose(f);
}

static void Notify(const char *fmt, ...)
{
    char buf[256];
    va_list a; va_start(a, fmt); vsnprintf(buf, sizeof buf, fmt, a); va_end(a);
    BEGIN_TEXT_COMMAND_THEFEED_POST("STRING");
    ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME(buf);
    END_TEXT_COMMAND_THEFEED_POST_TICKER();
    Log("bildirim: %s", buf);
}

static void Help(const char *text)
{
    BEGIN_TEXT_COMMAND_DISPLAY_HELP("STRING");
    ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME(text);
    END_TEXT_COMMAND_DISPLAY_HELP();
}

static void Text(const char *s, float x, float y, float scale, int r, int g, int b, bool centre)
{
    SET_TEXT_FONT(4); SET_TEXT_SCALE(scale); SET_TEXT_COLOUR(r, g, b, 255);
    SET_TEXT_OUTLINE(); SET_TEXT_CENTRE(centre);
    BEGIN_TEXT_COMMAND_DISPLAY_TEXT("STRING");
    ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME(s);
    END_TEXT_COMMAND_DISPLAY_TEXT(x, y);
}

static void Bar(float x, float y, float w, float progress, int r, int g, int b)
{
    progress = std::clamp(progress, 0.0f, 1.0f);
    DRAW_RECT(x, y, w + 0.004f, 0.014f, 0, 0, 0, 170);
    DRAW_RECT(x - w / 2 + w * progress / 2, y, w * progress, 0.008f, r, g, b, 230);
}

static float Dist(const Vector3 &a, const Vector3 &b)
{
    float dx = a.x - b.x, dy = a.y - b.y, dz = a.z - b.z;
    return std::sqrt(dx * dx + dy * dy + dz * dz);
}

static int Rnd(int lo, int hi) { return lo + std::rand() % (hi - lo + 1); }   // inclusive
static bool Chance(int percent) { return Rnd(1, 100) <= percent; }

static bool IsCop(Ped p)
{
    int t = GET_PED_TYPE(p);
    return t == 6 || t == 27 || t == 29;   // cop, swat, army
}

static bool IsCivilian(Ped p, Ped player)
{
    return p != player && DOES_ENTITY_EXIST(p) && !IS_PED_A_PLAYER(p) && IS_PED_HUMAN(p) && !IS_PED_INJURED(p) && !IsCop(p);
}

// ------------------------------------------------------------------------------------------ settings

struct Settings
{
    bool inMissions = false;      // also during missions
    bool witnesses = true;        // witness-based wanted levels
    int callMs = 7000;            // how long a witness needs to call the police
    float witnessRange = 40.0f;   // how far a witness can see a crime (gunshots: 1.5x)
    bool plates = true;           // reported cars are recognised by cops
    int plateMinutes = 5;         // how long a reported plate stays on the list
    bool vehicleSwap = true;      // swapping cars out of sight while wanted lowers the wanted level
    bool surrender = true;        // hands up and pay a fine instead of a shoot-out
    int surrenderKey = 'X';
    int finePerStar = 500;
    bool reactions = true;        // NPC reactions to guns, threats, crimes
    bool filming = true;          // bystanders film crimes with their phones
    bool carTheft = true;         // parked cars locked / alarmed / hotwire
    int lockedPercent = 55;
    int alarmPercent = 60;
    int lockpickKey = 'L';
    int lockpickMs = 6000;
    bool ownerReports = true;     // owners report stolen cars after a while
    bool hud = true;
};
static Settings g_set;

static int ParseKey(const wchar_t *s, int def)
{
    if (!s || !*s) return def;
    if (s[1] == 0) { wchar_t c = towupper(s[0]); if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) return (int)c; }
    if ((s[0] == 'F' || s[0] == 'f') && s[1] >= '1' && s[1] <= '9')
    {
        int n = _wtoi(s + 1);
        if (n >= 1 && n <= 24) return VK_F1 + n - 1;
    }
    int v = (int)wcstol(s, nullptr, 0);
    return v > 0 && v < 256 ? v : def;
}

static void LoadSettings()
{
    std::wstring ini = GameDir() + L"\\Gta6Tarzi.ini";
    if (GetFileAttributesW(ini.c_str()) == INVALID_FILE_ATTRIBUTES)
    {
        FILE *f = _wfopen(ini.c_str(), L"w");
        if (f)
        {
            fputs("; Gta6Tarzi ayarlari. 1 = acik, 0 = kapali. Tuslar: harf (X), F tusu (F9) ya da sanal tus kodu (0x58).\n"
                  "[Genel]\nGorevdeDeCalis=0\nEkranYazilari=1\n\n"
                  "[Polis]\n; Suc tek basina yildiz vermez; biri gorup polisi aramali (ya da bir polis gormeli).\nTanikSistemi=1\n"
                  "; Taniklarin polisi aramasi kac milisaniye surer\nAramaSuresi=7000\n; Bir tanigin sucu gorebilecegi mesafe (metre)\nTanikMesafesi=40\n"
                  "; Ihbar edilen plakayi polis tanir\nPlakaTanima=1\nPlakaSuresiDakika=5\n"
                  "; Arananken gozden uzakta araba degistirmek polisi sasirtir\nAracDegistirme=1\n"
                  "; 1-3 yildizda ellerini kaldirip teslim ol\nTeslimOl=1\nTeslimTusu=X\nYildizBasinaCeza=500\n\n"
                  "[NPC]\nTepkiler=1\n; Etraftakiler telefonla seni kayda alir\nKayit=1\n\n"
                  "[Araba]\nHirsizlik=1\n; Park halindeki arabalarin yuzde kaci kilitli\nKilitliOran=55\n; Kilitli arabalarin yuzde kacinda alarm var\nAlarmOran=60\n"
                  "MaymuncukTusu=L\nMaymuncukSuresi=6000\n; Sahibi bir sure sonra arabanin calindigini ihbar eder\nSahibiIhbarEder=1\n", f);
            fclose(f);
        }
    }
    auto I = [&](const wchar_t *sec, const wchar_t *key, int def) { return (int)GetPrivateProfileIntW(sec, key, def, ini.c_str()); };
    auto K = [&](const wchar_t *sec, const wchar_t *key, int def)
    {
        wchar_t buf[32]; GetPrivateProfileStringW(sec, key, L"", buf, 32, ini.c_str());
        return ParseKey(buf, def);
    };
    g_set.inMissions = I(L"Genel", L"GorevdeDeCalis", 0) != 0;
    g_set.hud = I(L"Genel", L"EkranYazilari", 1) != 0;
    g_set.witnesses = I(L"Polis", L"TanikSistemi", 1) != 0;
    g_set.callMs = std::max(2000, I(L"Polis", L"AramaSuresi", 7000));
    g_set.witnessRange = (float)std::max(10, I(L"Polis", L"TanikMesafesi", 40));
    g_set.plates = I(L"Polis", L"PlakaTanima", 1) != 0;
    g_set.plateMinutes = std::max(1, I(L"Polis", L"PlakaSuresiDakika", 5));
    g_set.vehicleSwap = I(L"Polis", L"AracDegistirme", 1) != 0;
    g_set.surrender = I(L"Polis", L"TeslimOl", 1) != 0;
    g_set.surrenderKey = K(L"Polis", L"TeslimTusu", 'X');
    g_set.finePerStar = std::max(0, I(L"Polis", L"YildizBasinaCeza", 500));
    g_set.reactions = I(L"NPC", L"Tepkiler", 1) != 0;
    g_set.filming = I(L"NPC", L"Kayit", 1) != 0;
    g_set.carTheft = I(L"Araba", L"Hirsizlik", 1) != 0;
    g_set.lockedPercent = I(L"Araba", L"KilitliOran", 55);
    g_set.alarmPercent = I(L"Araba", L"AlarmOran", 60);
    g_set.lockpickKey = K(L"Araba", L"MaymuncukTusu", 'L');
    g_set.lockpickMs = std::max(1500, I(L"Araba", L"MaymuncukSuresi", 6000));
    g_set.ownerReports = I(L"Araba", L"SahibiIhbarEder", 1) != 0;
    Log("ayarlar: tanik=%d arama=%dms menzil=%.0f plaka=%d teslim=%d tepki=%d kayit=%d hirsizlik=%d kilit=%d%% alarm=%d%%",
        g_set.witnesses, g_set.callMs, g_set.witnessRange, g_set.plates, g_set.surrender, g_set.reactions, g_set.filming,
        g_set.carTheft, g_set.lockedPercent, g_set.alarmPercent);
}

// ------------------------------------------------------------------------------------------ keyboard

static bool g_keyDown[256];
static bool KeyJustPressed(int vk)
{
    bool down = (GetAsyncKeyState(vk) & 0x8000) != 0;
    HWND fg = GetForegroundWindow(); DWORD pid = 0; GetWindowThreadProcessId(fg, &pid);
    if (pid != GetCurrentProcessId()) down = false;
    bool just = down && !g_keyDown[vk & 0xFF];
    g_keyDown[vk & 0xFF] = down;
    return just;
}

// ------------------------------------------------------------------------------------------ world state

static int g_now;
static Ped g_player;
static Player g_pl;
static Vector3 g_pos;
static std::vector<Ped> g_peds;          // peds within ~120 m, refreshed every 250 ms
static std::vector<Vehicle> g_vehicles;  // vehicles within ~40 m, refreshed every 500 ms
static int g_nextPedScan, g_nextVehScan;

static void ScanPeds()
{
    g_peds.clear();
    if (!pWorldGetAllPeds) return;
    static int arr[1024];
    int n = pWorldGetAllPeds(arr, 1024);
    for (int i = 0; i < n; i++)
    {
        Ped p = arr[i];
        if (p == g_player || !DOES_ENTITY_EXIST(p) || IS_PED_A_PLAYER(p) || !IS_PED_HUMAN(p)) continue;
        if (Dist(GET_ENTITY_COORDS(p), g_pos) <= 120.0f) g_peds.push_back(p);
    }
}

static void ScanVehicles()
{
    g_vehicles.clear();
    if (!pWorldGetAllVehicles) return;
    static int arr[1024];
    int n = pWorldGetAllVehicles(arr, 1024);
    for (int i = 0; i < n; i++)
    {
        Vehicle v = arr[i];
        if (!DOES_ENTITY_EXIST(v)) continue;
        if (Dist(GET_ENTITY_COORDS(v), g_pos) <= 40.0f) g_vehicles.push_back(v);
    }
}

// ------------------------------------------------------------------------------------------ wanted + plates

static std::map<Vehicle, int> g_reportedUntil;   // vehicle -> game time its plate stops being "wanted"
static int g_notoriety;                          // grows when people film you; makes calls faster

static void ReportVehicle(Vehicle v, const char *why)
{
    if (!g_set.plates || !v || !DOES_ENTITY_EXIST(v)) return;
    bool fresh = g_reportedUntil.find(v) == g_reportedUntil.end() || g_reportedUntil[v] < g_now;
    g_reportedUntil[v] = g_now + g_set.plateMinutes * 60000;
    SET_VEHICLE_IS_STOLEN(v, true);
    if (fresh) Notify("~o~Plaka ihbar edildi~s~ (%s): %s", why, GET_VEHICLE_NUMBER_PLATE_TEXT(v));
}

static bool IsReported(Vehicle v)
{
    auto it = g_reportedUntil.find(v);
    return it != g_reportedUntil.end() && it->second > g_now;
}

static void GiveWanted(int stars, const Vector3 &where, const char *why)
{
    if (stars > 5) stars = 5;
    int cur = GET_PLAYER_WANTED_LEVEL(g_pl);
    if (stars > cur)
    {
        SET_PLAYER_WANTED_LEVEL(g_pl, stars);
        SET_PLAYER_WANTED_LEVEL_NOW(g_pl);
        Log("aranma %d -> %d (%s)", cur, stars, why);
    }
    SET_PLAYER_WANTED_CENTRE_POSITION(g_pl, where.x, where.y, where.z);
}

// ------------------------------------------------------------------------------------------ crimes + witnesses

struct Crime
{
    int id;
    const char *name;
    int stars;
    Vector3 pos;
    Vehicle vehicle;    // car involved (reported with the crime), 0 if none
};

struct Witness
{
    Ped ped;
    Crime crime;
    int phase;          // 0 = running / shocked, 1 = calling
    int phaseStart;
    int callProgress;   // ms of call done
    int scaredUntil;    // call paused while the player aims at them
    int aimedMs;        // how long the player has been aiming at them while calling
    Blip blip;
};

static std::vector<Witness> g_witnesses;
static std::map<Vehicle, bool> g_alarmed;       // vehicles this mod locked -> has alarm
static int g_crimeId;
static std::map<int, int> g_crimeCooldown;      // crime kind -> next allowed time
static std::map<Ped, int> g_reactedUntil;       // ped -> no new reaction before this time
static std::set<Ped> g_deadCounted;
static std::map<Ped, int> g_assaultCooldown;
static int g_copKills;

static bool Cooldown(int kind, int ms)
{
    if (g_crimeCooldown[kind] > g_now) return false;
    g_crimeCooldown[kind] = g_now + ms;
    return true;
}

static bool IsWitness(Ped p)
{
    for (auto &w : g_witnesses) if (w.ped == p) return true;
    return false;
}

static void RemoveWitnessBlip(Witness &w)
{
    if (w.blip && DOES_BLIP_EXIST(w.blip)) REMOVE_BLIP(&w.blip);
    w.blip = 0;
}

static void ReleasePed(Ped p, bool flee)
{
    if (!DOES_ENTITY_EXIST(p) || IS_PED_INJURED(p)) return;
    SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(p, false);
    if (flee) { CLEAR_PED_TASKS(p); TASK_SMART_FLEE_PED(p, g_player, 150.0f, -1); SET_PED_KEEP_TASK(p, true); }
}

static void Film(Ped p)
{
    CLEAR_PED_TASKS(p);
    TASK_START_SCENARIO_IN_PLACE(p, "WORLD_HUMAN_MOBILE_FILM_SHOCKING");
    g_reactedUntil[p] = g_now + 20000;
}

static void Panic(Ped p, bool loud)
{
    int r = Rnd(1, 100);
    CLEAR_PED_TASKS(p);
    if (loud && r <= 20) TASK_COWER(p, Rnd(4000, 9000));
    else TASK_SMART_FLEE_PED(p, g_player, 120.0f, -1);
    if (Chance(40)) PLAY_SPEECH(p, loud ? "GENERIC_FRIGHTENED_HIGH" : "GENERIC_SHOCKED_HIGH");
    g_reactedUntil[p] = g_now + 12000;
}

// A crime happened at `pos`. Cops who see it give stars at once; civilians who see it run, film, or call.
// `victim` (alive) always becomes a caller if possible. Returns true if anyone noticed.
static bool CommitCrime(const char *name, int stars, float range, bool loud, Ped victim = 0, Vehicle vehicle = 0)
{
    int hour = GET_CLOCK_HOURS();
    if (hour >= 22 || hour < 5) range *= 0.65f;   // harder to see at night

    Crime c{ ++g_crimeId, name, stars, g_pos, vehicle };
    if (!vehicle && IS_PED_IN_ANY_VEHICLE(g_player)) c.vehicle = GET_VEHICLE_PED_IS_IN(g_player);

    // cops: immediate
    for (Ped p : g_peds)
    {
        if (!IsCop(p) || IS_PED_INJURED(p)) continue;
        float d = Dist(GET_ENTITY_COORDS(p), g_pos);
        if (d > range * 1.5f) continue;
        if (!HAS_ENTITY_CLEAR_LOS_TO_ENTITY(p, g_player)) continue;
        int cur = GET_PLAYER_WANTED_LEVEL(g_pl);
        if (stars >= 2 && cur >= stars && cur < 5 && Cooldown(200, 15000)) GiveWanted(cur + 1, g_pos, name);   // escalate in front of cops
        else GiveWanted(stars, g_pos, name);
        if (c.vehicle) ReportVehicle(c.vehicle, "polis gordu");
        Log("suc '%s': polis gordu", name);
        return true;
    }
    if (!g_set.witnesses) { GiveWanted(stars, g_pos, name); return true; }

    int callers = 0, filmers = 0, seen = 0;
    int maxCallers = stars >= 2 ? 2 : 1;

    auto addCaller = [&](Ped p, bool alreadyReacting)
    {
        if (IsWitness(p) || g_witnesses.size() >= 8) return false;
        Witness w{};
        w.ped = p; w.crime = c; w.phase = 0; w.phaseStart = g_now;
        if (!alreadyReacting) Panic(p, loud);
        SET_PED_KEEP_TASK(p, true);
        g_witnesses.push_back(w);
        callers++;
        return true;
    };

    if (victim && IsCivilian(victim, g_player) && Dist(GET_ENTITY_COORDS(victim), g_pos) < 60.0f)
    {
        CLEAR_PED_TASKS(victim);
        TASK_SMART_FLEE_PED(victim, g_player, 120.0f, -1);
        PLAY_SPEECH(victim, Chance(50) ? "GENERIC_CURSE_HIGH" : "GENERIC_INSULT_HIGH");
        g_reactedUntil[victim] = g_now + 12000;
        addCaller(victim, true);
        seen++;
    }

    for (Ped p : g_peds)
    {
        if (p == victim || !IsCivilian(p, g_player) || (IS_PED_IN_ANY_VEHICLE(p) && Chance(50))) continue;
        float d = Dist(GET_ENTITY_COORDS(p), g_pos);
        if (d > range) continue;
        bool hears = loud && d < range * 0.5f;     // gunshots and alarms are heard without looking
        if (!hears && !HAS_ENTITY_CLEAR_LOS_TO_ENTITY(p, g_player)) continue;
        seen++;
        if (IsWitness(p)) continue;
        if (callers < maxCallers && Chance(d < 15.0f ? 85 : 55)) { addCaller(p, false); continue; }
        if (g_set.filming && filmers < 2 && d > 12.0f && !loud && Chance(35)) { Film(p); filmers++; continue; }
        if (g_set.filming && filmers < 1 && d > 25.0f && Chance(25)) { Film(p); filmers++; continue; }
        if (g_set.reactions && g_reactedUntil[p] < g_now) Panic(p, loud);
    }

    if (filmers > 0)
    {
        int before = g_notoriety;
        g_notoriety += filmers;
        Notify("~p~Biri seni telefonla kayda aliyor!~s~");
        if (before / 10 != g_notoriety / 10)
            Notify("~p~Videon sosyal medyada yayiliyor!~s~ Taninirlik: %d (ihbarlar daha hizli)", g_notoriety);
    }
    Log("suc '%s' (%d yildiz): gorenler=%d arayanlar=%d kayit=%d", name, stars, seen, callers, filmers);
    if (seen == 0 && g_set.hud && stars >= 1) Notify("~g~Kimse gormedi:~s~ %s", name);
    return seen > 0;
}

static void UpdateWitnesses(int dt)
{
    int callMs = g_set.callMs;
    int bonus = g_notoriety > 40 ? 40 : g_notoriety;          // up to 40 % faster calls
    callMs = callMs * (100 - bonus) / 100;
    Entity aimed = IS_PLAYER_FREE_AIMING(g_pl) ? GET_ENTITY_PLAYER_IS_FREE_AIMING_AT(g_pl) : 0;

    for (size_t i = 0; i < g_witnesses.size();)
    {
        Witness &w = g_witnesses[i];
        bool gone = !DOES_ENTITY_EXIST(w.ped) || IS_PED_INJURED(w.ped) || IS_PED_DEAD_OR_DYING(w.ped);
        if (gone)
        {
            RemoveWitnessBlip(w);
            Log("tanik susturuldu (suc '%s')", w.crime.name);
            g_witnesses.erase(g_witnesses.begin() + i);
            continue;
        }
        Vector3 wp = GET_ENTITY_COORDS(w.ped);

        if (w.phase == 0 && g_now - w.phaseStart > 2500)
        {
            // stop and call
            CLEAR_PED_TASKS(w.ped);
            SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(w.ped, true);
            TASK_START_SCENARIO_IN_PLACE(w.ped, "WORLD_HUMAN_STAND_MOBILE");
            w.phase = 1; w.phaseStart = g_now;
            if (g_set.hud && !w.blip)
            {
                w.blip = ADD_BLIP_FOR_ENTITY(w.ped);
                SET_BLIP_COLOUR(w.blip, 1);
                SET_BLIP_SCALE(w.blip, 0.7f);
            }
        }
        else if (w.phase == 1)
        {
            if (aimed == w.ped)
            {
                // threatened mid-call: hands up, call paused; long enough and they drop the call
                if (w.scaredUntil < g_now) { CLEAR_PED_TASKS(w.ped); TASK_HANDS_UP(w.ped, 4000, g_player); }
                w.scaredUntil = g_now + 1500;
                w.aimedMs += dt;
                if (w.aimedMs > 1500)
                {
                    Notify("~g~Tanik korktu ve aramayi birakti.~s~");
                    RemoveWitnessBlip(w);
                    ReleasePed(w.ped, true);
                    g_reactedUntil[w.ped] = g_now + 60000;
                    // the threat itself can be seen by others
                    if (Cooldown(100, 5000)) CommitCrime("Silahli tehdit", 1, g_set.witnessRange * 0.6f, false);
                    g_witnesses.erase(g_witnesses.begin() + i);
                    continue;
                }
            }
            else if (w.scaredUntil < g_now)
            {
                if (w.aimedMs > 0) { TASK_START_SCENARIO_IN_PLACE(w.ped, "WORLD_HUMAN_STAND_MOBILE"); w.aimedMs = 0; }
                w.callProgress += dt;
            }

            if (g_set.hud && Dist(wp, g_pos) < 80.0f) DRAW_MARKER_ABOVE(wp, 230, 40, 40);

            if (w.callProgress >= callMs)
            {
                Crime c = w.crime;
                GiveWanted(c.stars, c.pos, c.name);
                Notify("~r~Polis ihbar aldi:~s~ %s", c.name);
                if (c.vehicle) ReportVehicle(c.vehicle, c.name);
                // one report per crime is enough: everyone else who saw it stops calling
                for (auto &o : g_witnesses)
                    if (o.crime.id == c.id) { RemoveWitnessBlip(o); ReleasePed(o.ped, true); o.ped = -1; }
                std::vector<Witness> keep;
                for (auto &o : g_witnesses) if (o.ped != -1) keep.push_back(o);
                g_witnesses.swap(keep);
                i = 0;
                continue;
            }
        }
        i++;
    }
}

static void DrawWitnessHud()
{
    if (!g_set.hud) return;
    int callMs = g_set.callMs * (100 - (g_notoriety > 40 ? 40 : g_notoriety)) / 100;
    const Witness *best = nullptr;
    int calling = 0;
    for (auto &w : g_witnesses)
        if (w.phase == 1) { calling++; if (!best || w.callProgress > best->callProgress) best = &w; }
    if (!best)
    {
        if (!g_witnesses.empty()) Text("~y~Birileri olanlari gordu...", 0.5f, 0.045f, 0.45f, 255, 255, 255, true);
        return;
    }
    char buf[128];
    if (best->scaredUntil > g_now) snprintf(buf, sizeof buf, "~g~TANIK KORKUYOR~s~ - nisan almaya devam et");
    else if (calling > 1) snprintf(buf, sizeof buf, "~r~%d TANIK POLISI ARIYOR~s~ (%s)", calling, best->crime.name);
    else snprintf(buf, sizeof buf, "~r~TANIK POLISI ARIYOR~s~ (%s)", best->crime.name);
    Text(buf, 0.5f, 0.035f, 0.45f, 255, 255, 255, true);
    Bar(0.5f, 0.075f, 0.16f, (float)best->callProgress / (float)callMs, 220, 50, 50);
}

static void ClearWitnesses()
{
    for (auto &w : g_witnesses) { RemoveWitnessBlip(w); if (DOES_ENTITY_EXIST(w.ped)) SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(w.ped, false); }
    g_witnesses.clear();
}

// ------------------------------------------------------------------------------------------ crime detection

static void DetectCrimes()
{
    bool inVeh = IS_PED_IN_ANY_VEHICLE(g_player);

    // gunfire
    if (IS_PED_SHOOTING(g_player) && Cooldown(1, 4000))
        CommitCrime("Silah sesi", 1, g_set.witnessRange * 1.5f, true);

    // car jacking (the driver you pull out is the first caller)
    if (IS_PED_JACKING(g_player) && Cooldown(2, 6000))
    {
        Vehicle v = GET_VEHICLE_PED_IS_TRYING_TO_ENTER(g_player);
        if (!v) v = GET_VEHICLE_PED_IS_IN(g_player);
        Ped driver = v ? GET_PED_IN_VEHICLE_SEAT(v, -1) : 0;
        if (driver == g_player) driver = 0;
        CommitCrime("Arac gasbi", 1, g_set.witnessRange, false, driver, v);
    }

    // breaking into a locked car (smashing the window)
    if (IS_PED_TRYING_TO_ENTER_A_LOCKED_VEHICLE(g_player) && Cooldown(3, 8000))
    {
        Vehicle v = GET_VEHICLE_PED_IS_TRYING_TO_ENTER(g_player);
        bool alarm = v && g_alarmed.count(v) && g_alarmed[v];
        if (alarm) START_VEHICLE_ALARM(v);
        CommitCrime("Arac hirsizligi", 1, g_set.witnessRange * (alarm ? 1.3f : 0.7f), alarm, 0, v);
    }

    // threatening someone with a gun
    if (!inVeh && IS_PLAYER_FREE_AIMING(g_pl) && IS_PED_ARMED(g_player, 4))
    {
        Entity e = GET_ENTITY_PLAYER_IS_FREE_AIMING_AT(g_pl);
        if (e && DOES_ENTITY_EXIST(e) && std::find(g_peds.begin(), g_peds.end(), e) != g_peds.end() && !IS_PED_INJURED(e))
        {
            Ped p = e;
            if (IsCop(p))
            {
                if (Cooldown(4, 3000) && HAS_ENTITY_CLEAR_LOS_TO_ENTITY(p, g_player)) GiveWanted(1, g_pos, "polise nisan");
            }
            else if (!IsWitness(p) && g_reactedUntil[p] < g_now && !IS_PED_IN_ANY_VEHICLE(p))
            {
                int r = Rnd(1, 100);
                CLEAR_PED_TASKS(p);
                if (r <= 60) { TASK_HANDS_UP(p, Rnd(5000, 9000), g_player); PLAY_SPEECH(p, "GENERIC_FRIGHTENED_HIGH"); }
                else if (r <= 88) { TASK_SMART_FLEE_PED(p, g_player, 150.0f, -1); PLAY_SPEECH(p, "GENERIC_SHOCKED_HIGH"); }
                else
                {
                    SET_PED_COMBAT_ATTRIBUTES(p, 46, true);   // always fight
                    SET_PED_COMBAT_ATTRIBUTES(p, 5, true);    // fight armed peds when unarmed
                    TASK_COMBAT_PED(p, g_player);
                    PLAY_SPEECH(p, "GENERIC_INSULT_HIGH");
                }
                g_reactedUntil[p] = g_now + 10000;
                // the victim calls as soon as you look away; others may see it too
                if (Cooldown(5, 5000)) CommitCrime("Silahli tehdit", 1, g_set.witnessRange * 0.6f, false, r <= 88 ? p : 0);
            }
        }
    }

    // assault / murder: scan for people the player has hurt
    for (Ped p : g_peds)
    {
        if (!DOES_ENTITY_EXIST(p)) continue;
        bool dead = IS_ENTITY_DEAD(p) || IS_PED_DEAD_OR_DYING(p);
        if (dead)
        {
            if (g_deadCounted.count(p)) continue;
            if (!HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY(p, g_player)) continue;
            g_deadCounted.insert(p);
            bool cop = IsCop(p);
            int wanted = GET_PLAYER_WANTED_LEVEL(g_pl);
            if (cop && wanted > 0)
            {
                // escalation while wanted: every second cop kill adds a star
                if (++g_copKills % 2 == 0) GiveWanted(wanted + 1, g_pos, "polis oldurme");
            }
            else CommitCrime(cop ? "Polis cinayeti" : "Cinayet", cop ? 3 : 2, g_set.witnessRange, true);
        }
        else if (HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY(p, g_player))
        {
            CLEAR_ENTITY_LAST_DAMAGE_ENTITY(p);
            if (g_assaultCooldown[p] > g_now) continue;
            g_assaultCooldown[p] = g_now + 8000;
            if (IsCop(p)) { GiveWanted(GET_PLAYER_WANTED_LEVEL(g_pl) > 0 ? GET_PLAYER_WANTED_LEVEL(g_pl) : 2, g_pos, "polise saldiri"); continue; }
            if (IsWitness(p)) continue;
            CommitCrime(inVeh ? "Yayaya carpma" : "Saldiri", 1, g_set.witnessRange * 0.8f, false, p);
        }
    }
}

// ------------------------------------------------------------------------------------------ plates + vehicle swap

static int g_prevWanted;
static Vehicle g_wantedVehicle;       // car the player was in when the police last saw them
static int g_swapTime;                // when the player switched cars out of sight
static bool g_swapPending;
static int g_nextPlateCheck;

static void UpdatePolice()
{
    int wanted = GET_PLAYER_WANTED_LEVEL(g_pl);
    Vehicle veh = IS_PED_IN_ANY_VEHICLE(g_player) ? GET_VEHICLE_PED_IS_IN(g_player) : 0;

    if (wanted > 0)
    {
        bool searching = ARE_PLAYER_STARS_GREYED_OUT(g_pl);
        if (!searching) { g_wantedVehicle = veh; g_swapPending = false; }
        else if (g_set.vehicleSwap && veh != g_wantedVehicle && !g_swapPending && (veh || g_wantedVehicle))
        {
            g_swapPending = true; g_swapTime = g_now;
            if (g_set.hud) Notify("~b~Arac degistirdin.~s~ Polis eski araci ariyor...");
        }
        if (g_swapPending && searching && g_now - g_swapTime > 10000)
        {
            g_swapPending = false;
            g_wantedVehicle = veh;
            SET_PLAYER_WANTED_LEVEL(g_pl, wanted - 1);
            SET_PLAYER_WANTED_LEVEL_NOW(g_pl);
            Notify("~g~Polis izini kaybetti~s~ (arac degisikligi)");
        }
        if (!searching && veh && g_set.plates) g_reportedUntil[veh] = g_now + g_set.plateMinutes * 60000;
    }
    else
    {
        if (g_prevWanted > 0)
        {
            g_copKills = 0;
            g_swapPending = false;
            if (veh && g_set.plates && g_wantedVehicle == veh)
                Notify("~o~Kurtuldun~s~ ama polis bu araci (%s) %d dakika arayacak.", GET_VEHICLE_NUMBER_PLATE_TEXT(veh), g_set.plateMinutes);
        }
        // plate recognition
        if (veh && IsReported(veh) && g_now >= g_nextPlateCheck)
        {
            g_nextPlateCheck = g_now + 500;
            for (Ped p : g_peds)
            {
                if (!IsCop(p) || IS_PED_INJURED(p)) continue;
                if (Dist(GET_ENTITY_COORDS(p), g_pos) > 30.0f) continue;
                if (!HAS_ENTITY_CLEAR_LOS_TO_ENTITY(p, g_player)) continue;
                GiveWanted(1, g_pos, "plaka tanindi");
                Notify("~r~Polis aranan plakayi tanidi!~s~");
                break;
            }
        }
    }
    g_prevWanted = wanted;

    if (g_set.hud && veh && IsReported(veh) && wanted == 0)
    {
        int left = (g_reportedUntil[veh] - g_now) / 1000;
        char buf[96]; snprintf(buf, sizeof buf, "~o~Aranan plaka~s~ %d:%02d", left / 60, left % 60);
        Text(buf, 0.94f, 0.80f, 0.42f, 255, 255, 255, true);
    }
}

// ------------------------------------------------------------------------------------------ surrender

static bool g_surrendered;
static int g_surrenderStart;

static int CashStatHash()
{
    Hash m = GET_ENTITY_MODEL(g_player);
    if (m == GET_HASH_KEY("player_zero")) return (int)GET_HASH_KEY("SP0_TOTAL_CASH");
    if (m == GET_HASH_KEY("player_one")) return (int)GET_HASH_KEY("SP1_TOTAL_CASH");
    if (m == GET_HASH_KEY("player_two")) return (int)GET_HASH_KEY("SP2_TOTAL_CASH");
    return 0;
}

static void EndSurrender(bool keepHandsUp)
{
    g_surrendered = false;
    if (!keepHandsUp) CLEAR_PED_TASKS(g_player);
    SET_PLAYER_CONTROL(g_pl, true);
}

static void UpdateSurrender()
{
    if (!g_set.surrender) return;
    int wanted = GET_PLAYER_WANTED_LEVEL(g_pl);

    if (!g_surrendered)
    {
        if (wanted < 1 || wanted > 3 || !IS_PED_ON_FOOT(g_player)) return;
        if (!KeyJustPressed(g_set.surrenderKey)) return;
        g_surrendered = true;
        g_surrenderStart = g_now;
        CLEAR_PED_TASKS(g_player);
        TASK_HANDS_UP(g_player, -1, 0);
        SET_PLAYER_CONTROL(g_pl, false);
        Notify("Ellerini kaldirdin. Bir polisin gelmesini bekle (iptal: tekrar bas).");
        return;
    }

    if (KeyJustPressed(g_set.surrenderKey) || wanted == 0 || IS_PLAYER_DEAD(g_pl) || g_now - g_surrenderStart > 25000)
    {
        EndSurrender(false);
        if (wanted > 0) Notify("Teslim olmaktan vazgectin.");
        return;
    }
    if (g_set.hud)
    {
        Text("~b~TESLIM OLUYORSUN~s~ - polis yaklasiyor", 0.5f, 0.88f, 0.45f, 255, 255, 255, true);
        Bar(0.5f, 0.925f, 0.14f, (float)(g_now - g_surrenderStart) / 25000.0f, 80, 140, 255);
    }
    for (Ped p : g_peds)
    {
        if (!IsCop(p) || IS_PED_INJURED(p)) continue;
        if (Dist(GET_ENTITY_COORDS(p), g_pos) > 6.0f) continue;
        // busted: fine instead of a shoot-out
        int fine = g_set.finePerStar * wanted;
        DO_SCREEN_FADE_OUT(800);
        pScriptWait(1000);
        SET_PLAYER_WANTED_LEVEL(g_pl, 0);
        SET_PLAYER_WANTED_LEVEL_NOW(g_pl);
        int h = CashStatHash(), cash = 0;
        if (h && STAT_GET_INT((Hash)h, &cash)) { if (fine > cash) fine = cash; STAT_SET_INT((Hash)h, cash - fine); }
        else fine = 0;
        ClearWitnesses();
        EndSurrender(false);
        pScriptWait(500);
        DO_SCREEN_FADE_IN(800);
        Notify("~b~Gozaltina alindin ve ceza kesildi:~s~ $%d", fine);
        Log("teslim oldu, ceza %d", fine);
        return;
    }
}

// ------------------------------------------------------------------------------------------ car theft

static std::set<Vehicle> g_vehSeen;          // vehicles already decided (locked or not)
static std::set<Vehicle> g_playerVehicles;   // vehicles the player has driven (never locked)
static std::map<Vehicle, int> g_ownerReportAt;
static Vehicle g_lastVeh;

struct Lockpick { bool active = false; Vehicle veh = 0; int start = 0; Vector3 startPos{}; };
static Lockpick g_pick;
static const char *kPickDict = "mini@repair";
static const char *kPickAnim = "fixing_a_ped";

static Vehicle NearestLockedVehicle(float maxDist)
{
    Vehicle best = 0; float bestD = maxDist;
    for (Vehicle v : g_vehicles)
    {
        int s = GET_VEHICLE_DOOR_LOCK_STATUS(v);
        if (s != 2 && s != 7) continue;
        if (GET_PED_IN_VEHICLE_SEAT(v, -1)) continue;
        float d = Dist(GET_ENTITY_COORDS(v), g_pos);
        if (d < bestD) { bestD = d; best = v; }
    }
    return best;
}

static void UpdateCarTheft(int dt)
{
    if (!g_set.carTheft) return;

    Vehicle veh = IS_PED_IN_ANY_VEHICLE(g_player) ? GET_VEHICLE_PED_IS_IN(g_player) : 0;
    if (veh && veh != g_lastVeh)
    {
        // just got in: a car we locked counts as stolen; its owner may report it later
        if (g_alarmed.count(veh) && !g_playerVehicles.count(veh))
        {
            SET_VEHICLE_IS_STOLEN(veh, true);
            if (g_set.ownerReports && Chance(60)) g_ownerReportAt[veh] = g_now + Rnd(90, 240) * 1000;
        }
        g_playerVehicles.insert(veh);
    }
    g_lastVeh = veh;

    // owner reports
    for (auto it = g_ownerReportAt.begin(); it != g_ownerReportAt.end();)
    {
        if (it->second <= g_now)
        {
            if (DOES_ENTITY_EXIST(it->first)) ReportVehicle(it->first, "sahibi ihbar etti");
            it = g_ownerReportAt.erase(it);
        }
        else ++it;
    }

    // lock parked cars as they come into range
    for (Vehicle v : g_vehicles)
    {
        if (g_vehSeen.count(v)) continue;
        g_vehSeen.insert(v);
        if (g_playerVehicles.count(v) || IS_ENTITY_A_MISSION_ENTITY(v)) continue;
        if (GET_PED_IN_VEHICLE_SEAT(v, -1)) continue;
        int cls = GET_VEHICLE_CLASS(v);
        if (cls == 8 || cls == 13 || cls == 14 || cls == 15 || cls == 16 || cls == 18 || cls == 21) continue; // bikes, boats, air, emergency, trains
        if (GET_VEHICLE_DOOR_LOCK_STATUS(v) > 1) continue;
        if (!Chance(g_set.lockedPercent)) continue;
        bool alarm = Chance(g_set.alarmPercent);
        SET_VEHICLE_DOORS_LOCKED(v, 7);                 // locked, window can be smashed
        SET_VEHICLE_ALARM(v, alarm);
        SET_VEHICLE_NEEDS_TO_BE_HOTWIRED(v, true);
        g_alarmed[v] = alarm;
    }

    // quiet lock picking
    if (!g_pick.active)
    {
        if (veh || !IS_PED_ON_FOOT(g_player) || IS_PED_GETTING_INTO_A_VEHICLE(g_player)) return;
        Vehicle target = NearestLockedVehicle(2.6f);
        if (!target) return;
        if (g_set.hud)
        {
            char buf[96]; snprintf(buf, sizeof buf, "Kilitli arac. Kilidi sessizce acmak icin ~b~%c~s~ bas.", (char)g_set.lockpickKey);
            Help(buf);
        }
        if (!KeyJustPressed(g_set.lockpickKey)) return;
        REQUEST_ANIM_DICT(kPickDict);
        for (int i = 0; i < 50 && !HAS_ANIM_DICT_LOADED(kPickDict); i++) pScriptWait(0);
        CLEAR_PED_TASKS(g_player);
        TASK_TURN_PED_TO_FACE_ENTITY(g_player, target, 600);
        pScriptWait(600);
        if (HAS_ANIM_DICT_LOADED(kPickDict)) TASK_PLAY_ANIM(g_player, kPickDict, kPickAnim, -1, 1);
        g_pick = { true, target, g_now, GET_ENTITY_COORDS(g_player) };
        // quiet crime: only people close by and looking notice
        CommitCrime("Kilit kurcalama", 1, g_set.witnessRange * 0.45f, false, 0, target);
        return;
    }

    bool moved = Dist(GET_ENTITY_COORDS(g_player), g_pick.startPos) > 1.0f;
    bool cancel = KeyJustPressed(g_set.lockpickKey) || moved || !DOES_ENTITY_EXIST(g_pick.veh) || IS_PED_INJURED(g_player) || IS_PED_IN_ANY_VEHICLE(g_player);
    if (cancel)
    {
        STOP_ANIM_TASK(g_player, kPickDict, kPickAnim);
        g_pick.active = false;
        return;
    }
    float prog = (float)(g_now - g_pick.start) / (float)g_set.lockpickMs;
    if (g_set.hud)
    {
        Text("Kilit aciliyor...", 0.5f, 0.88f, 0.45f, 255, 255, 255, true);
        Bar(0.5f, 0.925f, 0.14f, prog, 80, 200, 120);
    }
    if (prog >= 1.0f)
    {
        STOP_ANIM_TASK(g_player, kPickDict, kPickAnim);
        SET_VEHICLE_ALARM(g_pick.veh, false);
        SET_VEHICLE_DOORS_LOCKED(g_pick.veh, 1);
        g_alarmed[g_pick.veh] = false;
        Notify("~g~Kilit acildi.~s~ Arabayi calistirmak icin duz kontak yapman gerekecek.");
        g_pick.active = false;
    }
    (void)dt;
}

// ------------------------------------------------------------------------------------------ ambient reactions

static int g_nextAmbient;

static void UpdateAmbient()
{
    if (!g_set.reactions || g_now < g_nextAmbient) return;
    g_nextAmbient = g_now + 700;
    if (IS_PED_IN_ANY_VEHICLE(g_player)) return;
    bool gunOut = IS_PED_ARMED(g_player, 4);
    if (!gunOut) return;
    // people who notice a drawn gun close by back off
    for (Ped p : g_peds)
    {
        if (!IsCivilian(p, g_player) || IS_PED_IN_ANY_VEHICLE(p) || IsWitness(p)) continue;
        if (g_reactedUntil[p] > g_now || IS_PED_FLEEING(p) || IS_PED_IN_COMBAT(p, g_player)) continue;
        if (Dist(GET_ENTITY_COORDS(p), g_pos) > 9.0f || !IS_PED_FACING_PED(p, g_player, 100.0f)) continue;
        g_reactedUntil[p] = g_now + 15000;
        if (!Chance(45)) continue;
        CLEAR_PED_TASKS(p);
        TASK_SMART_FLEE_PED(p, g_player, 40.0f, 8000);
        PLAY_SPEECH(p, "GENERIC_SHOCKED_MED");
    }
}

// ------------------------------------------------------------------------------------------ housekeeping

static int g_nextCleanup;

static void Cleanup()
{
    if (g_now < g_nextCleanup) return;
    g_nextCleanup = g_now + 10000;
    for (auto it = g_reactedUntil.begin(); it != g_reactedUntil.end();)
        it = (!DOES_ENTITY_EXIST(it->first) || it->second < g_now - 60000) ? g_reactedUntil.erase(it) : std::next(it);
    for (auto it = g_assaultCooldown.begin(); it != g_assaultCooldown.end();)
        it = !DOES_ENTITY_EXIST(it->first) ? g_assaultCooldown.erase(it) : std::next(it);
    for (auto it = g_deadCounted.begin(); it != g_deadCounted.end();)
        it = !DOES_ENTITY_EXIST(*it) ? g_deadCounted.erase(it) : std::next(it);
    for (auto it = g_vehSeen.begin(); it != g_vehSeen.end();)
        it = !DOES_ENTITY_EXIST(*it) ? g_vehSeen.erase(it) : std::next(it);
    for (auto it = g_playerVehicles.begin(); it != g_playerVehicles.end();)
        it = !DOES_ENTITY_EXIST(*it) ? g_playerVehicles.erase(it) : std::next(it);
    for (auto it = g_alarmed.begin(); it != g_alarmed.end();)
        it = !DOES_ENTITY_EXIST(it->first) ? g_alarmed.erase(it) : std::next(it);
    for (auto it = g_reportedUntil.begin(); it != g_reportedUntil.end();)
        it = (!DOES_ENTITY_EXIST(it->first) || it->second < g_now) ? g_reportedUntil.erase(it) : std::next(it);
    if (g_notoriety > 0 && Chance(15)) g_notoriety--;   // people forget slowly
}

// ------------------------------------------------------------------------------------------ main loop

static void ScriptMain()
{
    std::srand(GetTickCount());
    LoadSettings();
    Log("Gta6Tarzi basladi (worldGetAllPeds=%d worldGetAllVehicles=%d)", pWorldGetAllPeds != nullptr, pWorldGetAllVehicles != nullptr);
    bool active = false;
    bool welcomed = false;
    int last = GET_GAME_TIMER();

    for (;;)
    {
        g_now = GET_GAME_TIMER();
        int dt = g_now - last; last = g_now;
        if (dt < 0 || dt > 500) dt = 0;

        g_pl = PLAYER_ID();
        g_player = PLAYER_PED_ID();
        bool canRun = DOES_ENTITY_EXIST(g_player) && IS_PLAYER_PLAYING(g_pl) && !IS_CUTSCENE_PLAYING() &&
                      !IS_PLAYER_SWITCH_IN_PROGRESS() && (g_set.inMissions || !GET_MISSION_FLAG());

        if (!canRun)
        {
            if (active)
            {
                SET_WANTED_LEVEL_MULTIPLIER(1.0f);   // give the game its own wanted system back (missions)
                ClearWitnesses();
                if (g_surrendered) EndSurrender(false);
                if (g_pick.active) g_pick.active = false;
                active = false;
            }
            pScriptWait(0);
            continue;
        }
        active = true;
        if (!welcomed && g_now > 15000)
        {
            welcomed = true;
            Notify("~y~Gta6Tarzi~s~ aktif: tanikli polis, plaka tanima, teslim olma (%c), maymuncuk (%c).",
                   (char)g_set.surrenderKey, (char)g_set.lockpickKey);
        }

        if (g_set.witnesses) SET_WANTED_LEVEL_MULTIPLIER(0.0f);   // stars only come from witnesses / cops (this mod)
        g_pos = GET_ENTITY_COORDS(g_player);

        if (IS_PLAYER_DEAD(g_pl))
        {
            ClearWitnesses();
            if (g_surrendered) EndSurrender(false);
            g_pick.active = false;
            pScriptWait(0);
            continue;
        }

        if (g_now >= g_nextPedScan) { g_nextPedScan = g_now + 250; ScanPeds(); }
        if (g_now >= g_nextVehScan) { g_nextVehScan = g_now + 500; ScanVehicles(); }

        if (!IS_PAUSE_MENU_ACTIVE())
        {
            DetectCrimes();
            UpdateWitnesses(dt);
            DrawWitnessHud();
            UpdatePolice();
            UpdateSurrender();
            UpdateCarTheft(dt);
            UpdateAmbient();
            Cleanup();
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
