using Acornima.Ast;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.ReactiveUI;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Azure.Core;
using Gambler.Bot.Core.Events;
using Gambler.Bot.Core.Helpers;
using Gambler.Bot.ViewModels;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace Gambler.Bot.Views;

public partial class MainView : ReactiveUserControl<MainViewModel>
{
    private Window parentWindow;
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
    }

    private void OnDetachedFromVisualTree(object sender, VisualTreeAttachmentEventArgs e)
    {
        if (parentWindow != null)
        {
            parentWindow.Closing -= OnWindowClosing;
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