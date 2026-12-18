using System.Windows;
using HospitalManagement.App.ViewModels;
using HospitalManagement.Data.DataModels;

namespace HospitalManagement.App.Views;

public partial class CreateAppointmentWindow : Window
{
    private readonly CreateAppointmentViewModel _viewModel;

    public CreateAppointmentWindow(CreateAppointmentViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        _viewModel.RegistrationRequested += () =>
        {
            var registration = new PatientInfoWindow(null, true, _viewModel.Search.BirthDate) { Owner = this };
            registration.ShowDialog();
            if (registration.SavedPatient is { } patient) _viewModel.SelectedPatient = patient;
            else SearchBox.Focus();
        };
        _viewModel.Saved += HandleSaved;
        _viewModel.Cancelled += HandleCancelled;
    }

    public bool? ShowFor(AppointmentModel? appointment, PatientModel? patient, Window owner)
    {
        Owner = owner;
        _viewModel.Initialize(appointment, patient);
        var result = ShowDialog();
        return Confirmation.Visibility == Visibility.Visible ? true : result;
    }

    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (!_viewModel.Searching) return;
        if (e.Key == System.Windows.Input.Key.K && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
            e.Handled = SearchBox.Focus();
        if (e.Key == System.Windows.Input.Key.Down && SearchBox.IsKeyboardFocused && Results.Items.Count > 0)
        {
            Results.SelectedIndex = 0;
            (Results.ItemContainerGenerator.ContainerFromIndex(0) as System.Windows.Controls.ListBoxItem)?.Focus();
            e.Handled = true;
        }
        if (e.Key == System.Windows.Input.Key.Enter && Results.IsKeyboardFocusWithin && Results.SelectedItem is PatientModel p)
        {
            _viewModel.ChooseCommand.Execute(p);
            e.Handled = true;
        }
    }

    private void HandleSaved(object? sender, EventArgs e)
    {
        BookingForm.Visibility = Visibility.Collapsed;
        Confirmation.Visibility = Visibility.Visible;
        Done.Focus();
    }

    private void DoneClick(object sender, RoutedEventArgs e) => DialogResult = true;
    private void PrintTokenClick(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.CanPrintToken) return;
        try
        {
            var printer = new System.Windows.Controls.PrintDialog();
            if (printer.ShowDialog() != true) return;
            var slip = (FrameworkElement)((DataTemplate)FindResource("TokenSlip")).LoadContent();
            slip.DataContext = _viewModel;
            var width = Math.Min(50 * 96 / 25.4, printer.PrintableAreaWidth);
            slip.Measure(new Size(width, double.PositiveInfinity));
            slip.Arrange(new Rect(0, 0, width, slip.DesiredSize.Height));
            slip.UpdateLayout();
            printer.PrintVisual(slip, "Queue token");
        }
        catch (Exception)
        {
            MessageBox.Show(this, "Unable to print the token. Check the printer and try again.",
                "Print token", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
    private void HandleCancelled(object? sender, EventArgs e) { DialogResult = false; Close(); }
}
