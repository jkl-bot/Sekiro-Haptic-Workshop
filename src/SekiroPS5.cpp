// me3 input module for the owner's Steam Sekiro 1.06 x64 installation only.
// Input lives in this process. No virtual controller, no other window input,
// no executable code patching, no background installer or global hooks.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#define DIRECTINPUT_VERSION 0x0800
#include <windows.h>
#include <dinput.h>
#include <Xinput.h>
#include <new>
#include <cwchar>
#include <cstring>
#include <cstddef>

namespace {
struct Frame {
    volatile LONG sequence;
    DWORD format, game, updated;
    XINPUT_STATE keys;
    volatile LONG ready, polls, filtered, active, centered, camera, stale, direct;
};
static_assert(offsetof(Frame,ready)==32 && sizeof(Frame)==64,"Expected the 64-byte PadLink contract");
Frame* link=nullptr;
HANDLE shared=nullptr;
DWORD gamePID;
bool Connect() {
    wchar_t name[80]={};
    gamePID=GetCurrentProcessId();
    swprintf_s(name,L"Local\\SekiroPS5_v1_%lu",gamePID);
    shared=CreateFileMappingW(INVALID_HANDLE_VALUE,nullptr,PAGE_READWRITE,0,64,name);
    if(!shared)return false;
    link=static_cast<Frame*>(MapViewOfFile(shared,FILE_MAP_WRITE|FILE_MAP_READ,0,0,64));
    return link!=nullptr;
}
void Disconnect(){
    if(link){UnmapViewOfFile(link);link=nullptr;}
    if(shared){CloseHandle(shared);shared=nullptr;}
}
DWORD WINAPI ReadPlayStation(DWORD slot,XINPUT_STATE* out) {
    if(!out)return ERROR_BAD_ARGUMENTS;
    *out={};
    if(slot!=0||!link)return ERROR_DEVICE_NOT_CONNECTED;
    InterlockedIncrement(&link->polls);
    // A stalled reader is a centered pad, including both triggers and POV.
    // Only complete snapshots from this game session are consumed.
    bool ok=false;
    for(int i=0;i<5;i++){
        LONG id=link->sequence;
        if((id&1)!=0){YieldProcessor();continue;}
        MemoryBarrier();
        DWORD tag=link->format,pid=link->game,stamp=link->updated;
        XINPUT_STATE snapshot=link->keys;
        MemoryBarrier();
        if(id!=link->sequence)continue;
        if(tag!=0x35445331u||pid!=gamePID||GetTickCount()-stamp>130u)break;
        *out=snapshot;ok=true;break;
    }
    if(!ok){
        // Packet zero differs from all valid initial snapshots.
        InterlockedIncrement(&link->stale);
        link->camera=0;
        return ERROR_SUCCESS;
    }
    auto& p=out->Gamepad;
    if(p.wButtons||p.bLeftTrigger||p.bRightTrigger||p.sThumbLX||p.sThumbLY||p.sThumbRX||p.sThumbRY)
        InterlockedIncrement(&link->active);
    link->camera=LONG(USHORT(p.sThumbRX))|LONG(DWORD(USHORT(p.sThumbRY))<<16);
    if(link->camera==0)InterlockedIncrement(&link->centered);
    return ERROR_SUCCESS;
}
DWORD WINAPI EffectHandledByHost(DWORD slot,XINPUT_VIBRATION*) {
    // The original two-motor output must not replace actuator/trigger effects.
    return slot==0?ERROR_SUCCESS:ERROR_DEVICE_NOT_CONNECTED;
}
using Factory=HRESULT (WINAPI*)(HINSTANCE,DWORD,REFIID,LPVOID*,LPUNKNOWN);
Factory directFactory=nullptr;
struct Wide {
    using API=IDirectInput8W;using Device=LPDIRECTINPUTDEVICE8W;
    using Callback=LPDIENUMDEVICESCALLBACKW;using Info=DIDEVICEINSTANCEW;
    using Text=LPCWSTR;using Format=LPDIACTIONFORMATW;
    using Semantic=LPDIENUMDEVICESBYSEMANTICSCBW;using Config=LPDICONFIGUREDEVICESPARAMSW;
    static REFIID id(){return IID_IDirectInput8W;}
};
struct Ansi {
    using API=IDirectInput8A;using Device=LPDIRECTINPUTDEVICE8A;
    using Callback=LPDIENUMDEVICESCALLBACKA;using Info=DIDEVICEINSTANCEA;
    using Text=LPCSTR;using Format=LPDIACTIONFORMATA;
    using Semantic=LPDIENUMDEVICESBYSEMANTICSCBA;using Config=LPDICONFIGUREDEVICESPARAMSA;
    static REFIID id(){return IID_IDirectInput8A;}
};
// Only the in-game DirectInput list is filtered. Keyboard, mouse and other
// non-controller devices continue through the original Windows object.
template<class D> class OnePad final: public D::API {
    using Info=typename D::Info;
    using Callback=typename D::Callback;
    typename D::API* inner;
    LONG refs=1;
    struct Filter{Callback callback;LPVOID user;};
    static BOOL CALLBACK Enum(const Info* x,LPVOID ctx){
        auto f=static_cast<Filter*>(ctx);
        DWORD type=GET_DIDEVICE_TYPE(x->dwDevType);
        // The legacy gamepad path incorrectly interprets independent triggers
        // as camera axes. Never let a duplicate DS5 enter it.
        DWORD product=x->guidProduct.Data1;
        if(product==0x0ce6054c||product==0x0df2054c||type==DI8DEVTYPE_GAMEPAD||
           type==DI8DEVTYPE_JOYSTICK){
            InterlockedIncrement(&link->filtered);return DIENUM_CONTINUE;
        }
        return f->callback(x,f->user);
    }
public:
    explicit OnePad(typename D::API* x):inner(x){}
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid,LPVOID* result) override{
        if(!result)return E_POINTER;
        if(riid==IID_IUnknown||riid==D::id()){*result=static_cast<typename D::API*>(this);AddRef();return S_OK;}
        return inner->QueryInterface(riid,result);
    }
    ULONG STDMETHODCALLTYPE AddRef() override{return InterlockedIncrement(&refs);}
    ULONG STDMETHODCALLTYPE Release() override{
        LONG n=InterlockedDecrement(&refs);if(!n){inner->Release();delete this;}return n;
    }
    HRESULT STDMETHODCALLTYPE CreateDevice(REFGUID guid,typename D::Device* dev,LPUNKNOWN outer) override{
        if(guid==GUID_Joystick){if(dev)*dev=nullptr;InterlockedIncrement(&link->filtered);return DIERR_DEVICENOTREG;}
        return inner->CreateDevice(guid,dev,outer);
    }
    HRESULT STDMETHODCALLTYPE EnumDevices(DWORD type,Callback cb,LPVOID user,DWORD flags) override{
        if(!cb)return DIERR_INVALIDPARAM;
        if(type==DI8DEVCLASS_GAMECTRL||type==DI8DEVTYPE_GAMEPAD||type==DI8DEVTYPE_JOYSTICK){
            InterlockedIncrement(&link->filtered);return DI_OK;
        }
        Filter f={cb,user};
        return inner->EnumDevices(type,Enum,&f,flags);
    }
    HRESULT STDMETHODCALLTYPE GetDeviceStatus(REFGUID id) override{return inner->GetDeviceStatus(id);}
    HRESULT STDMETHODCALLTYPE RunControlPanel(HWND h,DWORD f) override{return inner->RunControlPanel(h,f);}
    HRESULT STDMETHODCALLTYPE Initialize(HINSTANCE h,DWORD v) override{return inner->Initialize(h,v);}
    HRESULT STDMETHODCALLTYPE FindDevice(REFGUID g,typename D::Text s,LPGUID p) override{return inner->FindDevice(g,s,p);}
    HRESULT STDMETHODCALLTYPE EnumDevicesBySemantics(typename D::Text s,typename D::Format a,typename D::Semantic cb,LPVOID t,DWORD f) override{
        return inner->EnumDevicesBySemantics(s,a,cb,t,f);
    }
    HRESULT STDMETHODCALLTYPE ConfigureDevices(LPDICONFIGUREDEVICESCALLBACK cb,typename D::Config c,DWORD f,LPVOID r) override{
        return inner->ConfigureDevices(cb,c,f,r);
    }
};
HRESULT WINAPI GameInput(HINSTANCE h,DWORD version,REFIID riid,LPVOID* pp,LPUNKNOWN outer){
    HRESULT status=directFactory(h,version,riid,pp,outer);
    if(FAILED(status)||!pp||!*pp||outer)return status;
    void* proxy=nullptr;
    if(riid==IID_IDirectInput8A)proxy=new(std::nothrow)OnePad<Ansi>(static_cast<IDirectInput8A*>(*pp));
    if(riid==IID_IDirectInput8W)proxy=new(std::nothrow)OnePad<Wide>(static_cast<IDirectInput8W*>(*pp));
    if(proxy){*pp=proxy;InterlockedIncrement(&link->direct);}
    return status;
}
#ifndef CHECK_PAD_ABI
// Fixed input import data for 1.06. Do not operate on unrelated processes,
// unrecognized game versions, alternate imports or another input mod.
int Enable(){
    wchar_t path[MAX_PATH]={};
    DWORD n=GetModuleFileNameW(nullptr,path,MAX_PATH);
    auto base=reinterpret_cast<BYTE*>(GetModuleHandleW(nullptr));
    if(!base||n<11||n>=MAX_PATH||_wcsicmp(path+n-11,L"\\sekiro.exe")!=0)return -1;
    auto header=reinterpret_cast<const IMAGE_NT_HEADERS64*>(base+reinterpret_cast<const IMAGE_DOS_HEADER*>(base)->e_lfanew);
    if(header->FileHeader.TimeDateStamp!=0x5FA3E066||header->OptionalHeader.SizeOfImage!=0x42D2000)return -2;
    auto di=reinterpret_cast<const ULONGLONG*>(base+0x3AF4348);
    auto xi=reinterpret_cast<const ULONGLONG*>(base+0x3AF4E20);
    if(di[0]>0x42D1F00||di[1]!=0||strcmp(reinterpret_cast<const char*>(base+di[0]+2),"DirectInput8Create")||
       xi[0]!=(IMAGE_ORDINAL_FLAG64|3)||xi[1]!=(IMAGE_ORDINAL_FLAG64|2)||xi[2]!=0)return -3;
    auto get=reinterpret_cast<void**>(base+0x2929BF8);
    auto set=reinterpret_cast<void**>(base+0x2929BF0);
    auto create=reinterpret_cast<void**>(base+0x2929118);
    if(!*get||!*set||!*create)return -4;
    directFactory=reinterpret_cast<Factory>(*create);
    // These three controller slots occupy the same read-only data page.
    DWORD old=0,tmp=0;
    if(!VirtualProtect(base+0x2929000,4096,PAGE_READWRITE,&old))return -5;
    InterlockedExchangePointer(create,reinterpret_cast<void*>(&GameInput));
    InterlockedExchangePointer(set,reinterpret_cast<void*>(&EffectHandledByHost));
    InterlockedExchangePointer(get,reinterpret_cast<void*>(&ReadPlayStation));
    VirtualProtect(base+0x2929000,4096,old,&tmp);
    return 1;
}
#endif
}
#ifndef CHECK_PAD_ABI
BOOL WINAPI DllMain(HINSTANCE,DWORD reason,LPVOID reserved) {
    if(reason==DLL_PROCESS_ATTACH&&Connect()){
        link->ready=Enable();
    }else if(reason==DLL_PROCESS_DETACH&&reserved!=nullptr){Disconnect();}
    return TRUE;
}
#else
#include <cstdio>
static BOOL CALLBACK Unexpected(const DIDEVICEINSTANCEW*,LPVOID data){(*static_cast<int*>(data))++;return DIENUM_CONTINUE;}
int main(){
    if(!Connect())return 1;
    link->sequence=2;link->format=0x35445331;link->game=gamePID;link->updated=GetTickCount();
    link->keys={};link->keys.dwPacketNumber=4;
    link->keys.Gamepad.wButtons=0x1000;link->keys.Gamepad.bLeftTrigger=31;link->keys.Gamepad.bRightTrigger=201;
    link->keys.Gamepad.sThumbRY=-32768;
    XINPUT_STATE test{};
    if(ReadPlayStation(0,&test)||memcmp(&test,&link->keys,sizeof(test)))return 2;
    if(ReadPlayStation(1,&test)!=ERROR_DEVICE_NOT_CONNECTED||test.Gamepad.wButtons)return 3;
    link->updated-=190;
    if(ReadPlayStation(0,&test)||test.Gamepad.sThumbRY||test.Gamepad.bRightTrigger||test.dwPacketNumber)return 4;
    link->updated=GetTickCount();link->sequence=3;
    if(ReadPlayStation(0,&test)||test.Gamepad.wButtons)return 5;
    link->sequence=4;link->game=0;
    if(ReadPlayStation(0,&test)||test.Gamepad.wButtons)return 6;
    if(EffectHandledByHost(0,nullptr)!=ERROR_SUCCESS)return 7;
    directFactory=DirectInput8Create;
    IDirectInput8W* di=nullptr;
    if(FAILED(GameInput(GetModuleHandleW(nullptr),DIRECTINPUT_VERSION,IID_IDirectInput8W,(void**)&di,nullptr)))return 8;
    int count=0;
    if(FAILED(di->EnumDevices(DI8DEVCLASS_GAMECTRL,Unexpected,&count,DIEDFL_ATTACHEDONLY))||count||link->filtered!=1)return 9;
    if(FAILED(di->GetDeviceStatus(GUID_SysKeyboard))||FAILED(di->GetDeviceStatus(GUID_SysMouse)))return 10;
    di->Release();
    IDirectInput8A* narrow=nullptr;
    if(FAILED(GameInput(GetModuleHandleW(nullptr),DIRECTINPUT_VERSION,IID_IDirectInput8A,(void**)&narrow,nullptr)))return 11;
    narrow->Release();
    if(link->direct!=2)return 12;
    Disconnect();puts("PASS PS5 ABI, both triggers, sticks, stale/partial/disconnected input, secondary controller filter, keyboard/mouse.");return 0;
}
#endif
