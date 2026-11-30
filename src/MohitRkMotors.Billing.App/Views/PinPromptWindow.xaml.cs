using System;
using System.Windows;
using System.Windows.Input;

namespace MohitRkMotors.Billing.App.Views
{
    public partial class PinPromptWindow : Window
    {
        private readonly Func<string, bool> _validator;
        private readonly bool _isSetupMode;

        public string EnteredSecret { get; private set; }

        public PinPromptWindow(Func<string, bool> validator, string title = "Operator Sign In", string headerText = "Enter Operator PIN / Password", string submitText = "Unlock")
        {
            _validator = validator ?? throw new ArgumentNullException(nameof(validator));
            _isSetupMode = false;
            InitializeComponent();
            Title = title;
            HeaderText.Text = headerText;
            SubmitButton.Content = submitText;
            Loaded += (s, e) => PinBox.Focus();
        }

        private PinPromptWindow(string title, string headerText, string submitText)
        {
            _isSetupMode = true;
            InitializeComponent();
            Title = title;
            HeaderText.Text = headerText;
            SubmitButton.Content = submitText;
            ConfirmPanel.Visibility = Visibility.Visible;
            Loaded += (s, e) => PinBox.Focus();
        }

        public static PinPromptWindow CreateSetupDialog(
            string title = "Set Admin Password",
            string headerText = "Create an Admin Password to protect Settings, Bill Deletion, and Device Transfer:")
        {
            return new PinPromptWindow(title, headerText, "Save & Continue");
        }

        private void PinBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
                AttemptUnlock();
        }

        private void Unlock_Click(object sender, RoutedEventArgs e) => AttemptUnlock();

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void AttemptUnlock()
        {
            if (_isSetupMode)
            {
                var secret = PinBox.Password ?? string.Empty;
                if (secret.Length < 4)
                {
                    ErrorText.Text = "Password must be at least 4 characters.";
                    PinBox.Focus();
                    return;
                }
                if (!string.Equals(secret, ConfirmPinBox.Password, StringComparison.Ordinal))
                {
                    ErrorText.Text = "Passwords do not match. Please try again.";
                    ConfirmPinBox.Clear();
                    ConfirmPinBox.Focus();
                    return;
                }

                EnteredSecret = secret;
                DialogResult = true;
                Close();
                return;
            }

            if (_validator(PinBox.Password))
            {
                EnteredSecret = PinBox.Password;
                DialogResult = true;
                Close();
            }
            else
            {
                ErrorText.Text = "Incorrect PIN or password. Please try again.";
                PinBox.Clear();
                PinBox.Focus();
            }
        }
    }
}
