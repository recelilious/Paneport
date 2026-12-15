// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;

namespace Paneport.UI.Views;

/// <summary>
/// The Steam sign-in page: the account name and the password, then the approval in the Steam
/// mobile app, a code, or a QR code for the Steam app on another device (S7.1.7).
/// </summary>
/// <remarks>Its data context is a <see cref="Core.ViewModels.SignInViewModel"/>.</remarks>
public sealed partial class SignInPage : UserControl
{
    /// <summary>Creates the page.</summary>
    public SignInPage()
    {
        InitializeComponent();
    }
}
