using System.Configuration;
using System.Data;
using System.Windows;

namespace SimpleAudioMixer;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
// Fully-qualified because UseWindowsForms (for the system-tray NotifyIcon) adds an
// implicit global "using System.Windows.Forms;", which makes the bare "Application"
// name ambiguous with System.Windows.Forms.Application.
public partial class App : System.Windows.Application
{
}

