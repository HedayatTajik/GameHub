using ImposterGame.Models;
using ImposterGame.Services;
using Microsoft.AspNetCore.Components;
using Radzen;

namespace ImposterGame.Pages
{
    public partial class AppSettingsDialog : ComponentBase, IDisposable
    {
        [Inject] public GameService GameService { get; set; } = default!;
        [Inject] public LocalizationService L { get; set; } = default!;
        [Inject] private AudioHapticService AudioHaptic { get; set; } = default!;
        [Inject] private DialogService DialogService { get; set; } = default!;
        [Inject] private NavigationManager NavigationManager { get; set; } = default!;

        protected bool CanInstallPwa => AudioHaptic.CanInstallPwa;
        protected bool IsStandalone => AudioHaptic.IsStandalone;
        protected bool ShowIosInstallHint => !CanInstallPwa && AudioHaptic.IsIosInstallHintEligible;
        protected GameSettings Settings => GameService.Settings;

        protected override void OnInitialized()
        {
            AudioHaptic.OnPwaStateChanged += HandlePwaStateChanged;
        }

        protected override async Task OnAfterRenderAsync(bool firstRender)
        {
            if (firstRender)
            {
                await GameService.LoadSettingsAsync();
                await AudioHaptic.EnsurePwaSubscribedAsync();
                StateHasChanged();
            }
        }

        private void HandlePwaStateChanged()
        {
            _ = InvokeAsync(StateHasChanged);
        }

        protected async Task SetLanguage(string language)
        {
            Settings.Language = language;
            await GameService.SaveSettingsAsync();
            await AudioHaptic.PlayClickAsync(Settings.SoundEnabled);
        }

        protected async Task OnDarkModeChanged(bool value)
        {
            Settings.DarkMode = value;
            await GameService.SaveSettingsAsync();
        }

        protected async Task OnSoundChanged(bool value)
        {
            Settings.SoundEnabled = value;
            await GameService.SaveSettingsAsync();
            if (value)
            {
                await AudioHaptic.PlayClickAsync(true);
            }
        }

        protected async Task InstallApp()
        {
            await AudioHaptic.PromptInstallPwaAsync();
        }

        protected void OpenPrivacyPage()
        {
            DialogService.Close(false);
            NavigationManager.NavigateTo("privacy");
        }

        protected void CloseDialog()
        {
            DialogService.Close(true);
        }

        public static DialogOptions CreateDialogOptions() => new()
        {
            Width = "min(94vw, 480px)",
            CloseDialogOnOverlayClick = true,
            ShowClose = true,
            Draggable = false,
            Resizable = false,
            CssClass = "mobile-settings-dialog"
        };

        public void Dispose()
        {
            AudioHaptic.OnPwaStateChanged -= HandlePwaStateChanged;
        }
    }
}
