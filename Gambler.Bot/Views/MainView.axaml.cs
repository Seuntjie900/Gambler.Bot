using Acornima.Ast;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.ReactiveUI;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Azure.Core;
using Gambler.Bot.Classes;
using Gambler.Bot.Core.Events;
using Gambler.Bot.Core.Helpers;
using Gambler.Bot.ViewModels;
using Gambler.Bot.ViewModels.Common;
using Gambler.Bot.Views.Common;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Reactive;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace Gambler.Bot.Views;

public partial class MainView : ReactiveUserControl<MainViewModel>
{
    private Window parentWindow;
    private IDisposable updateProgressHandler;
    static MainView _instance;
    
    public MainView()
    {
        InitializeComponent();
        _instance=this;
        
        //wvBypass.WebViewCreated += WvBypass_WebViewCreated;
        //PART_WebView.
        this.AttachedToVisualTree += OnAttachedToVisualTree;
        this.DetachedFromVisualTree += OnDetachedFromVisualTree;
       
    }

   
    private void OnAttachedToVisualTree(object sender, VisualTreeAttachmentEventArgs e)
    {
         parentWindow = this.FindAncestorOfType<Window>();
        if (parentWindow != null)
        {
            parentWindow.Closing += OnWindowClosing;
        }
        updateProgressHandler?.Dispose();
        updateProgressHandler = ViewModel?.ShowUpdateProgress.RegisterHandler(ShowUpdateProgress);
    }

    private void OnDetachedFromVisualTree(object sender, VisualTreeAttachmentEventArgs e)
    {
        if (parentWindow != null)
        {
            parentWindow.Closing -= OnWindowClosing;
        }
        updateProgressHandler?.Dispose();
        updateProgressHandler = null;
    }

    // Blocks every window of the app until the update is downloaded, then closes them all so it can be installed.
    private async Task ShowUpdateProgress(IInteractionContext<UpdateProgressViewModel, Unit?> context)
    {
        var desktop = Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
        // the dialog itself only blocks its owner
        List<Window> others = desktop?.Windows.Where(w => w != parentWindow && w.IsEnabled).ToList() ?? new List<Window>();
        others.ForEach(w => w.IsEnabled = false);
        try
        {
            await new UpdateProgressWindow { DataContext = context.Input }.ShowDialog(parentWindow);
        }
        finally
        {
            others.ForEach(w => w.IsEnabled = true);
        }
        context.SetOutput(null);
        if (context.Input.ReadyToInstall)
        {
            others.ForEach(w => w.Close());
            parentWindow.Close();
        }
    }
    private bool closing;
    private bool closed;

    // The window stays open, disabled, until the last bet is saved, and then closes itself.
    private async void OnWindowClosing(object sender, WindowClosingEventArgs e)
    {
        if (closed)
            return;
        if (e.CloseReason == WindowCloseReason.OSShutdown)
        {
            closed = true;
            AppUpdater.CancelApplyOnExit();
            ViewModel.CloseNow();
            return;
        }
        e.Cancel = true;
        if (closing)
            return;
        closing = true;
        Window window = parentWindow;
        window.IsEnabled = false;
        try
        {
            await ViewModel.CloseAsync();
        }
        catch (Exception ex)
        {
            Trace.TraceError(ex.ToString());
        }
        closed = true;
        // posted: this may still be running inside the Closing event
        Dispatcher.UIThread.Post(window.Close);
    }

}
public static class ExtensionMethods
{
    public static async Task<object> InvokeAsync(this MethodInfo @this, object obj, params object[] parameters)
    {
        var task = (Task)@this.Invoke(obj, parameters);
        await task.ConfigureAwait(false);
        var resultProperty = task.GetType().GetProperty("Result");
        return resultProperty.GetValue(task);
    }
}