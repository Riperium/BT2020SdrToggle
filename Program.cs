using NvAPIWrapper;
using NvAPIWrapper.Display;
using NvAPIWrapper.Native.Display;

namespace BT2020SdrToggle;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        NVIDIA.Initialize();

        try
        {
            var displays = Display.GetDisplays();
            if (displays.Length == 0)
            {
                MessageBox.Show("No se encontraron pantallas NVIDIA.");
                return;
            }

            Application.Run(new ToggleForm(displays));
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error de NVAPI: {ex.Message}", "BT.2020 SDR",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            NVIDIA.Unload();
        }
    }
}

internal sealed class ToggleForm : Form
{
    private readonly ComboBox _displays = new();
    private readonly Label _status = new();
    private readonly Dictionary<Display, ColorDataColorimetry> _initialColorimetry = new();
    private readonly HashSet<Display> _changedDisplays = new();

    public ToggleForm(Display[] displays)
    {
        Text = "BT.2020 SDR";
        ClientSize = new Size(540, 230);
        MinimumSize = new Size(440, 230);
        StartPosition = FormStartPosition.CenterScreen;

        _displays.DropDownStyle = ComboBoxStyle.DropDownList;
        _displays.DisplayMember = nameof(Display.Name);
        _displays.Items.AddRange(displays);
        _displays.SelectedIndex = 0;
        _displays.Dock = DockStyle.Fill;

        foreach (var display in displays)
            _initialColorimetry[display] = display.DisplayDevice.CurrentColorData.Colorimetry;

        var bt2020Button = new Button { Text = "Enviar BT.2020 RGB", AutoSize = true, Dock = DockStyle.Fill };
        bt2020Button.Click += (_, _) => RunForSelectedDisplay(
            display =>
            {
                SetColorimetry(display, ColorDataColorimetry.BT2020RGB);
                _status.Text = $"BT.2020 RGB aplicado a {display.Name}.";
            });

        var normalButton = new Button { Text = "Restaurar normal", AutoSize = true, Dock = DockStyle.Fill };
        normalButton.Click += (_, _) => RunForSelectedDisplay(display =>
        {
            RestoreColorimetry(display);
            _status.Text = $"Colorimetría inicial restaurada en {display.Name}.";
        });

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            ColumnCount = 2,
            RowCount = 4
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var heading = new Label
        {
            Text = "Selecciona la pantalla NVIDIA:",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(3, 0, 3, 8)
        };
        layout.Controls.Add(heading, 0, 0);
        layout.SetColumnSpan(heading, 2);
        layout.Controls.Add(_displays, 0, 1);
        layout.SetColumnSpan(_displays, 2);
        layout.Controls.Add(bt2020Button, 0, 2);
        layout.Controls.Add(normalButton, 1, 2);

        _status.Text = "No cambia HDR. Al cerrar, restaura la colorimetría inicial.";
        _status.AutoSize = true;
        _status.Anchor = AnchorStyles.Left | AnchorStyles.Top;
        _status.Margin = new Padding(3, 10, 3, 3);
        layout.Controls.Add(_status, 0, 3);
        layout.SetColumnSpan(_status, 2);
        Controls.Add(layout);

        FormClosing += (_, _) =>
        {
            foreach (var display in _changedDisplays.ToArray())
            {
                try
                {
                    RestoreColorimetry(display);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, $"No se pudo restaurar {display.Name}: {ex.Message}",
                        "BT.2020 SDR", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        };
    }

    private void RunForSelectedDisplay(Action<Display> action)
    {
        if (_displays.SelectedItem is not Display display)
            return;

        try
        {
            action(display);
        }
        catch (Exception ex)
        {
            _status.Text = $"No se pudo aplicar el cambio: {ex.Message}";
            MessageBox.Show(this, $"Error de NVAPI: {ex.Message}", "BT.2020 SDR",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void RestoreColorimetry(Display display)
    {
        SetColorimetry(display, _initialColorimetry[display]);
        _changedDisplays.Remove(display);
    }

    private void SetColorimetry(Display display, ColorDataColorimetry colorimetry)
    {
        var current = display.DisplayDevice.CurrentColorData;
        display.DisplayDevice.SetColorData(new ColorData(
            current.ColorFormat,
            colorimetry,
            current.DynamicRange,
            current.ColorDepth,
            current.SelectionPolicy,
            current.DesktopColorDepth));

        if (colorimetry == _initialColorimetry[display])
            _changedDisplays.Remove(display);
        else
            _changedDisplays.Add(display);
    }
}
