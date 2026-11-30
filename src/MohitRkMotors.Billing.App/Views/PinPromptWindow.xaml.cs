using System;
using System.Windows;
using System.Windows.Input;
using MohitRkMotors.Billing.Core.Models;

namespace MohitRkMotors.Billing.App.Views
{
    public partial class PinPromptWindow : Window
    {
        private readonly Func<string, bool> _singlePinValidator;
        private readonly Func<string, string, AppUser> _multiUserAuthenticator;

        public AppUser AuthenticatedUser { get; private set; }

        public PinPromptWindow(Func<string, bool> validator)
        {
            _singlePinValidator = validator ?? throw new ArgumentNullException(nameof(validator));
            InitializeComponent();
            TitlePromptText.Text = "Enter Operator PIN / Password";
            Height = 210;
            Loaded += (s, e) => PinBox.Focus();
        }

        public PinPromptWindow(Func<string, string, AppUser> authenticator)
        {
            _multiUserAuthenticator = authenticator ?? throw new ArgumentNullException(nameof(authenticator));
            InitializeComponent();
            TitlePromptText.Text = "Operator / Owner Sign In";
            UsernamePanel.Visibility = Visibility.Visible;
            Loaded += (s, e) => PinBox.Focus();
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
            if (_multiUserAuthenticator != null)
            {
                var user = _multiUserAuthenticator(UsernameBox.Text, PinBox.Password);
                if (user != null)
                {
                    AuthenticatedUser = user;
                    DialogResult = true;
                    Close();
                    return;
                }
            }
            else if (_singlePinValidator(PinBox.Password))
            {
                DialogResult = true;
                Close();
                return;
            }

            ErrorText.Text = "Invalid credentials. Please try again.";
            PinBox.Clear();
            PinBox.Focus();
        }
    }
}
