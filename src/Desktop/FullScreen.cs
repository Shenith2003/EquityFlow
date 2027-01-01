using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Interop;
using Screen=System.Windows.Forms.Screen;

namespace EquityFlow;

public partial class Shell
{
    bool fullScreen;
    WindowState priorState;
    WindowStyle priorStyle;
    ResizeMode priorResize;
    Rect priorBounds;
    Button? expandButton;

    [DllImport("user32.dll",SetLastError=true)]
    static extern bool SetWindowPos(nint window,nint after,int x,int y,int width,int height,uint flags);

    Button FullScreenButton()
    {
        expandButton=Btn("",ToggleFullScreen).Gap(right:8);
        UpdateFullScreenButton();
        return expandButton;
    }

    void UpdateFullScreenButton()
    {
        if(expandButton==null)return;
        string caption=(fullScreen?L("Exit full screen","පූර්ණ තිරයෙන් ඉවත් වන්න"):L("Full screen","පූර්ණ තිරය"))+"  ·  F11";
        expandButton.Content=Glyph(fullScreen?"\uE73F":"\uE740","Soft");
        expandButton.ToolTip=caption;
        AutomationProperties.SetName(expandButton,caption);
    }

    void ToggleFullScreen()
    {
        if(fullScreen){RestoreWindow();return;}
        var hwnd=new WindowInteropHelper(this).Handle;
        var display=Screen.FromHandle(hwnd).Bounds;
        priorState=WindowState;
        priorStyle=WindowStyle;
        priorResize=ResizeMode;
        priorBounds=WindowState==WindowState.Normal?new(Left,Top,ActualWidth,ActualHeight):RestoreBounds;
        WindowState=WindowState.Normal;
        WindowStyle=WindowStyle.None;
        ResizeMode=ResizeMode.NoResize;
        fullScreen=true;
        // Monitor bounds are physical pixels. Avoid stretching across displays or using the taskbar work area.
        if(!SetWindowPos(hwnd,0,display.Left,display.Top,display.Width,display.Height,0x0040))
        {
            RestoreWindow();
            throw new InvalidOperationException(L("Unable to enter full screen.","පූර්ණ තිරයට පිවිසීමට නොහැකි විය."));
        }
        UpdateFullScreenButton();
    }

    void RestoreWindow()
    {
        fullScreen=false;
        WindowState=WindowState.Normal;
        ResizeMode=priorResize;
        WindowStyle=priorStyle;
        Left=priorBounds.Left;Top=priorBounds.Top;
        Width=priorBounds.Width;Height=priorBounds.Height;
        WindowState=priorState;
        UpdateFullScreenButton();
    }
}
