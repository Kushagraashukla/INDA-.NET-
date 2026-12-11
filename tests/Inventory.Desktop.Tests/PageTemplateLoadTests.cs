using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Markup;

namespace Inventory.Desktop.Tests;

/// <summary>
/// Loads every screen's template with the application's real resource dictionaries. A missing or
/// wrongly ordered <c>StaticResource</c> compiles cleanly and fails only when the screen is opened,
/// so no view-model test can catch it.
/// </summary>
[Collection(SharedUiState.Name)]
public sealed class PageTemplateLoadTests
{
    private static readonly string[] Dictionaries =
    [
        "Theme/Palette.Light.xaml", "Theme/Tokens.xaml", "Theme/Controls.xaml", "Theme/Components.xaml", "Views/PageTemplates.xaml",
    ];

    [Fact]
    public void Every_screen_template_loads_with_the_application_resources()
    {
        var failures = new List<string>();
        var loaded = 0;
        RunOnStaThread(() =>
        {
            var application = System.Windows.Application.Current ?? new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (var path in Dictionaries)
            {
                application.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/Inventory.Desktop;component/{path}") });
            }

            foreach (var (key, template) in Templates(application.Resources))
            {
                try
                {
                    template.LoadContent();
                    loaded++;
                }
                catch (XamlParseException ex)
                {
                    failures.Add($"{(key as DataTemplateKey)?.DataType ?? key}: {ex.InnerException?.Message ?? ex.Message}");
                }
            }
        });

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
        Assert.True(loaded > 30, $"Only {loaded} templates were loaded.");
    }

    private static IEnumerable<(object Key, DataTemplate Template)> Templates(ResourceDictionary dictionary)
    {
        foreach (var merged in dictionary.MergedDictionaries.SelectMany(Templates))
        {
            yield return merged;
        }

        foreach (var key in dictionary.Keys)
        {
            if (dictionary[key] is DataTemplate template)
            {
                yield return (key, template);
            }
        }
    }

    private static void RunOnStaThread(Action action)
    {
        ExceptionDispatchInfo? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
#pragma warning disable CA1031 // rethrown on the test thread
            catch (Exception ex)
#pragma warning restore CA1031
            {
                error = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        // The loaded elements belong to the finished thread but listen weakly for language changes:
        // collect them so a later language switch on another thread does not reach them.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        error?.Throw();
    }
}
