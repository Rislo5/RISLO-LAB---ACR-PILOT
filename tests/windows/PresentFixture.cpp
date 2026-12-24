// CI-only synthetic DXGI workload. No game files or GPU drivers are installed.
#include <windows.h>
#include <d3d11.h>
#include <wrl/client.h>
#include <cstdio>
using Microsoft::WRL::ComPtr;
int main() {
    HWND h = CreateWindowW(L"STATIC",L"ACR Pilot / Synthetic DXGI fixture",WS_OVERLAPPEDWINDOW|WS_VISIBLE,
                           20,20,400,300,nullptr,nullptr,GetModuleHandleW(nullptr),nullptr);
    if(!h)return 2;
    DXGI_SWAP_CHAIN_DESC desc = {};
    desc.BufferCount=2;
    desc.BufferDesc.Width=320;
    desc.BufferDesc.Height=200;
    desc.BufferDesc.Format=DXGI_FORMAT_R8G8B8A8_UNORM;
    desc.BufferUsage=DXGI_USAGE_RENDER_TARGET_OUTPUT;
    desc.OutputWindow=h;
    desc.SampleDesc.Count=1;
    desc.Windowed=TRUE;
    desc.SwapEffect=DXGI_SWAP_EFFECT_FLIP_DISCARD;
    ComPtr<ID3D11Device> dev;
    ComPtr<ID3D11DeviceContext> ctx;
    ComPtr<IDXGISwapChain> swap;
    HRESULT hr=D3D11CreateDeviceAndSwapChain(nullptr,D3D_DRIVER_TYPE_WARP,nullptr,0,nullptr,0,
              D3D11_SDK_VERSION,&desc,&swap,&dev,nullptr,&ctx);
    if(FAILED(hr)){std::printf("WARP creation failed 0x%08lx\n",hr);return 3;}
    ComPtr<ID3D11Texture2D> back;
    ComPtr<ID3D11RenderTargetView> view;
    if(FAILED(swap->GetBuffer(0,IID_PPV_ARGS(&back)))||FAILED(dev->CreateRenderTargetView(back.Get(),nullptr,&view)))return 4;
    ULONGLONG start=GetTickCount64();
    for(unsigned frame=0;GetTickCount64()-start<85000;frame++){
        MSG msg;
        while(PeekMessageW(&msg,nullptr,0,0,PM_REMOVE)){TranslateMessage(&msg);DispatchMessageW(&msg);}
        float rgba[]={0.1f,0.2f+float(frame%64)/640,0.25f,1.0f};
        ctx->ClearRenderTargetView(view.Get(),rgba);
        hr=swap->Present(0,0);
        if(FAILED(hr)){std::printf("Present failed 0x%08lx\n",hr);return 5;}
        if(!frame){std::printf("First DXGI Present HRESULT 0x%08lx\n",hr);std::fflush(stdout);}
        Sleep(16);
    }
    return 0;
}
