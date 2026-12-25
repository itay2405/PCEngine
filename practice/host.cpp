// Loads only the scripting runtime of an installed Unity game, without the game: real classes, fields and methods to test the readers on.
// Host64 il2cpp <GameAssembly.dll> <il2cpp_data>    Host64 mono <mono dll> <Managed>
// Prints "ready" (or what went wrong), then calls the per-frame method a game with UI would call, until a line arrives on its input.
#include <windows.h>
#include <stdio.h>
#include <string>
static HMODULE lib; template<class T> static T F(const char* n) { auto f = (T)GetProcAddress(lib, n); if (!f) { printf("no %s\n", n); fflush(stdout); exit(2); } return f; }
typedef void* P; static volatile bool stop; static DWORD WINAPI Wait(P) { char b[16]; fgets(b, 16, stdin); stop = true; return 0; }
static std::string Utf(const wchar_t* w) { char b[2048]; WideCharToMultiByte(CP_UTF8, 0, w, -1, b, 2048, 0, 0); return b; }
static LONG WINAPI Bad(EXCEPTION_POINTERS* e) { printf("crashed %lx at %p\n", e->ExceptionRecord->ExceptionCode, e->ExceptionRecord->ExceptionAddress); fflush(stdout); ExitProcess(3); }

int wmain(int argc, wchar_t** argv) {
    if (argc < 4) return 1; SetErrorMode(SEM_FAILCRITICALERRORS | SEM_NOGPFAULTERRORBOX); SetUnhandledExceptionFilter(Bad); std::wstring dll = argv[2]; auto dir = dll.substr(0, dll.find_last_of(L'\\')); SetDllDirectoryW(dir.c_str());
    lib = LoadLibraryW(dll.c_str()); if (!lib) { printf("not loaded %lu\n", GetLastError()); return 2; } P frame = 0; auto data = Utf(argv[3]); CreateThread(0, 0, Wait, 0, 0, 0);
    if (!wcscmp(argv[1], L"il2cpp")) {
        F<void(*)(const char*)>("il2cpp_set_data_dir")(data.c_str()); F<P(*)(const char*)>("il2cpp_init")("IL2CPP Root Domain"); P dom = F<P(*)()>("il2cpp_domain_get")(); if (!dom) { printf("no domain\n"); return 2; }
        P as = F<P(*)(P, const char*)>("il2cpp_domain_assembly_open")(dom, "UnityEngine.UIModule"); P k = as ? F<P(*)(P, const char*, const char*)>("il2cpp_class_from_name")(F<P(*)(P)>("il2cpp_assembly_get_image")(as), "UnityEngine", "Canvas") : 0;
        frame = k ? F<P(*)(P, const char*, int)>("il2cpp_class_get_method_from_name")(k, "SendWillRenderCanvases", 0) : 0; printf("ready %p\n", frame); fflush(stdout);
        while (!stop) { if (frame) (*(void(**)(P))frame)(frame); Sleep(5); }
    } else {
        F<void(*)(const char*)>("mono_set_assemblies_path")(data.c_str()); P dom = F<P(*)(const char*, const char*)>("mono_jit_init_version")("Unity Root Domain", dll.find(L"mono.dll") != std::wstring::npos ? "v2.0.50727" : "v4.0.30319"); if (!dom) { printf("no domain\n"); return 2; }
        auto open = F<P(*)(P, const char*)>("mono_domain_assembly_open"); auto image = F<P(*)(P)>("mono_assembly_get_image"); auto from = F<P(*)(P, const char*, const char*)>("mono_class_from_name"); auto method = F<P(*)(P, const char*, int)>("mono_class_get_method_from_name"); auto compile = F<P(*)(P)>("mono_compile_method");
        WIN32_FIND_DATAW fd; HANDLE h = FindFirstFileW((std::wstring(argv[3]) + L"\\*.dll").c_str(), &fd); if (h != INVALID_HANDLE_VALUE) do { auto n = Utf(fd.cFileName); if (n != "mscorlib.dll") open(dom, (data + "\\" + n).c_str()); } while (FindNextFileW(h, &fd));
        P as = open(dom, (data + "\\UnityEngine.UIModule.dll").c_str()); if (!as) as = open(dom, (data + "\\UnityEngine.dll").c_str()); P k = as ? from(image(as), "UnityEngine", "Canvas") : 0; P m = k ? method(k, "SendWillRenderCanvases", 0) : 0; if (m) frame = compile(m); printf("ready %p\n", frame); fflush(stdout);
        while (!stop) { if (frame) ((void(*)())frame)(); Sleep(5); }
    }
    ExitProcess(0);
}
