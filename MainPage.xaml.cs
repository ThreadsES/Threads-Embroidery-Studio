using ThreadsES.Controls;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Dispatching;
using System.Runtime.InteropServices;
using System.Diagnostics;

namespace ThreadsES;

public partial class MainPage : ContentPage
{
    private ToolboxManager? _toolbox;
    private DeveloperOptionsPopup? _devPopup;
    private RulerDrawable? _rulerDrawable;
    private DrawingSurface? _drawingSurface;
    private const int SingleClickDelayMs = 300;
    private System.Threading.CancellationTokenSource? _singleClickCts;
    private bool _devPopupInitialized = false;
    private int _popupInitAttempts = 0;
    private const int MaxPopupInitAttempts = 5;
    private bool _initialSetupDone = false;

    public MainPage()
    {
        InitializeComponent();
        _drawingSurface = this.FindByName<DrawingSurface>("DrawingSurfaceHost");
        _rulerDrawable = _drawingSurface?.RulerDrawable;

        // If toolbox exists later it will attach the ruler host; if toolbox already created, attach now
        if (_drawingSurface != null && _toolbox != null)
        {
            _toolbox.AttachRulersHost(_drawingSurface.RulerView, _drawingSurface.RulerDrawable);
        }

        MainLayout.SizeChanged += (_, _) =>
        {
            if (_toolbox == null || MainLayout.Width <= 0 || MainLayout.Height <= 0) return;
            _toolbox.Refresh(MainLayout.Width, MainLayout.Height);
            ApplyRulerState();
        };
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();

        if (!_initialSetupDone)
        {
            TryInitializeInitialToolbox();
            _initialSetupDone = true;
        }

        ApplyRulerState();

        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (_drawingSurface != null)
            {
                _drawingSurface.InvalidateRuler();
            }
        });

        if (!_devPopupInitialized && _popupInitAttempts == 0) 
        {
            TryInitializeDeveloperPopupDeferred();
        }
    }

    private void TryInitializeInitialToolbox()
    {
        if (_toolbox != null) return;

        if (MainLayout.Width <= 0 || MainLayout.Height <= 0)
        {
            void handler(object? s, EventArgs e)
            {
                if (MainLayout.Width > 0 && MainLayout.Height > 0)
                {
                    MainLayout.SizeChanged -= handler;
                    CreateToolbox();
                }
            }
            MainLayout.SizeChanged += handler;
            return;
        }

        CreateToolbox();
    }

    private void CreateToolbox()
    {
        Debug.WriteLine("[MainPage] CreateToolbox called");
        _toolbox = new ToolboxManager(MainLayout, MainLayout.Width, MainLayout.Height);
        _toolbox.RulersChanged += ApplyRulerState;
        // Attach ruler host if drawing surface is available
        if (_drawingSurface != null)
        {
            _toolbox.AttachRulersHost(_drawingSurface.RulerView, _drawingSurface.RulerDrawable);
        }
        ApplyRulerState();
        Debug.WriteLine("[MainPage] Toolbox created, attempting to initialize dev popup");
        TryInitializeDeveloperPopupDeferred();
    }

    private void TryInitializeDeveloperPopupDeferred()
    {
        if (_devPopupInitialized || _toolbox == null) return;
        
#if WINDOWS
        var dq = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        if (dq != null)
        {
            dq.TryEnqueue(() => InitializeDeveloperPopup());
            return;
        }
#endif
        MainThread.BeginInvokeOnMainThread(() => InitializeDeveloperPopup());
    }

    private void InitializeDeveloperPopup()
    {
        if (_devPopupInitialized || _toolbox == null) return;
        if (_popupInitAttempts >= MaxPopupInitAttempts) return;
        _popupInitAttempts++;

        try
        {
            if (MainLayout.Width <= 0 || MainLayout.Height <= 0)
            {
                ScheduleRetry();
                return;
            }
            
            _devPopup = new DeveloperOptionsPopup(_toolbox);
            
            MainThread.BeginInvokeOnMainThread(() =>
            {
                try
                {
                    if (_devPopup != null && MainLayout != null)
                    {
                        // Add developer popup via toolbox manager so it is guaranteed topmost
                        _toolbox.SafeAddTop(_devPopup);
                        AbsoluteLayout.SetLayoutBounds(_devPopup, new Rect(40, 40, AbsoluteLayout.AutoSize, AbsoluteLayout.AutoSize));
                        _devPopupInitialized = true;
                        Debug.WriteLine($"[DevPopup] Initialized on attempt {_popupInitAttempts}");
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[DevPopup] Error adding to layout: {ex.Message}");
                    _devPopup = null;
                    ScheduleRetry();
                }
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[DevPopup] Exception on creation: {ex.Message}");
            _devPopup = null;
            ScheduleRetry();
        }
    }

    private void ScheduleRetry()
    {
        if (_popupInitAttempts >= MaxPopupInitAttempts) 
        { 
            Debug.WriteLine("[DevPopup] Max attempts reached, giving up."); 
            return; 
        }
        
        int delay = 100 * _popupInitAttempts;
        MainThread.BeginInvokeOnMainThread(() => 
            System.Threading.Tasks.Task.Delay(delay).ContinueWith(_ => 
                TryInitializeDeveloperPopupDeferred()));
    }

    private void ApplyRulerState()
    {
        if (_toolbox == null) return;
        // Toolbox manager will update the attached drawable if present
        // Ensure the drawing surface invalidates to reflect any changes
        _drawingSurface?.InvalidateRuler();
    }

    private void OnDevHotspotDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (_devPopup == null) return;
        _devPopup.IsVisible = !_devPopup.IsVisible;
    }

    public void ScheduleSingleClick(Action singleAction)
    {
        _singleClickCts?.Cancel();
        var cts = new System.Threading.CancellationTokenSource();
        _singleClickCts = cts;
        _ = System.Threading.Tasks.Task.Run(async () =>
        {
            try
            {
                await System.Threading.Tasks.Task.Delay(SingleClickDelayMs, cts.Token);
                if (!cts.Token.IsCancellationRequested)
                    MainThread.BeginInvokeOnMainThread(singleAction);
            }
            catch (System.Threading.Tasks.TaskCanceledException) { }
        });
    }

    public void CancelPendingSingleClick() => _singleClickCts?.Cancel();
}
