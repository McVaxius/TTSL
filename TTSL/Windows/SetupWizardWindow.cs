using System;
using TTSL.Ui;
using AethertekUI;
using AethertekUI.Dalamud;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace TTSL.Windows;

public sealed class SetupWizardWindow : Window, IDisposable
{
    private readonly MaterialWindowMotion windowMotion = new();
    private readonly MaterialWindowLock movementLock = new();
    private bool materialBackdropStylePushed;
    private enum SetupMode
    {
        LocalHud,
        LocalAndWeb,
        WebOnly,
    }

    private sealed class WizardDraft
    {
        public SetupMode Mode;
        public bool ShowConditionPanel;
        public bool ShowRepairSummary;
        public bool ShowPartyStatus;
        public bool ShowPartyRadar;
        public bool KrangleEnabled;
        public bool DtrBarEnabled;
        public string RemoteServerUrl = string.Empty;

        public static WizardDraft From(Configuration configuration)
            => new()
            {
                Mode = configuration.RemoteServerEnabled
                    ? configuration.OverlayEnabled
                        ? SetupMode.LocalAndWeb
                        : SetupMode.WebOnly
                    : SetupMode.LocalHud,
                ShowConditionPanel = configuration.ShowConditionPanel,
                ShowRepairSummary = configuration.ShowRepairSummary,
                ShowPartyStatus = configuration.ShowPartyStatus,
                ShowPartyRadar = configuration.ShowPartyRadar,
                KrangleEnabled = configuration.KrangleEnabled,
                DtrBarEnabled = configuration.DtrBarEnabled,
                RemoteServerUrl = configuration.RemoteServerUrl ?? string.Empty,
            };
    }

    private readonly Plugin plugin;
    private WizardDraft? draft;
    private string accountId = string.Empty;
    private string finishError = string.Empty;
    private int step;
    private bool dismissFirstRunOnClose;

    public SetupWizardWindow(Plugin plugin)
        : base("TTSL Setup Wizard##TTSLSetupWizard")
    {
        this.plugin = plugin;
        Flags = ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.AlwaysAutoResize;
        Size = new Vector2(560f, 0f);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public void Dispose()
    {
    }

    public void OpenWithFreshDraft(string resolvedAccountId, bool firstRun)
    {
        accountId = resolvedAccountId;
        draft = WizardDraft.From(plugin.Configuration);
        step = 0;
        finishError = string.Empty;
        dismissFirstRunOnClose = firstRun;
        IsOpen = true;
    }

    public override void OnClose()
    {
        DismissFirstRunIfNeeded();
        ResetDraft();
    }

    public override void PreDraw()
    {
        var width = 560f * ImGui.GetIO().FontGlobalScale;
        ImGui.SetNextWindowSizeConstraints(new Vector2(width, 0), new Vector2(width, float.MaxValue));
        if (TtslPresentation.HasMaterial || plugin.Appearance.BackgroundEnabled)
        {
            ImGui.PushStyleColor(ImGuiCol.WindowBg, Vector4.Zero);
            materialBackdropStylePushed = true;
        }
        windowMotion.Prepare(this, reducedMotion: !plugin.Configuration.UiStylingEnabled, roundedCorners: plugin.Configuration.UiStylingEnabled);
        movementLock.Apply(this, plugin.Configuration.UiWindowsLocked);
    }

    public override void PostDraw()
    {
        movementLock.Restore(this);
        windowMotion.Restore(this);
        ReleaseMaterialBackdropStyle();
        UiGui.ImageTitleWithStatus(this, "TTSL " + UiText.T("Setup Wizard"), plugin.OriginalIcon, status: plugin.TitlebarStatus);
    }

    private void ReleaseMaterialBackdropStyle()
    {
        if (!materialBackdropStylePushed) return;
        ImGui.PopStyleColor();
        materialBackdropStylePushed = false;
    }

    public override void Draw()
    {
        ReleaseMaterialBackdropStyle();
        plugin.Appearance.PrepareBackgroundOpacity(this, ImGui.IsWindowAppearing());
        MaterialSkin.Backdrop();
        using var structuralBackgrounds = MaterialSkin.StructuralBackgroundStyle();
        windowMotion.DrawChrome();
        if (MaterialTheme.Current.IsLcars) MaterialLcars.Header(UiText.T("Setup Wizard"));
        UiGui.TitleWithButtons("TTSL Setup Wizard","TTSL "+UiText.T("Setup Wizard"), this);
        TtslPresentation.Panel(DrawSteps, 0);
        if (MaterialTheme.Current.IsLcars) MaterialLcars.Footer(UiText.T("Setup Wizard"));
    }

    private void DrawSteps()
    {
        draft ??= WizardDraft.From(plugin.Configuration);

        UiGui.Text($"Step {step + 1} of 3");
        ImGui.Separator();
        ImGui.Spacing();

        switch (step)
        {
            case 0:
                DrawModeStep();
                break;
            case 1:
                DrawPanelsStep();
                break;
            default:
                DrawRemoteAndReviewStep();
                break;
        }

        if (!string.IsNullOrWhiteSpace(finishError))
        {
            ImGui.Spacing();
            UiGui.TextColored(new Vector4(1f, 0.45f, 0.35f, 1f), finishError);
        }

        ImGui.Spacing();
        ImGui.Separator();
        DrawNavigation();
    }

    private void DrawModeStep()
    {
        DrawHeading("Where should TTSL show your HUD?");
        UiGui.TextWrapped("Choose a starting mode. The wizard changes only the settings shown here; advanced web permissions, refresh intervals, radar sizing, icons, and labels stay as they are.");
        ImGui.Spacing();

        DrawModeChoice(
            "Local HUD",
            SetupMode.LocalHud,
            "Show the in-game TTSL window without publishing to the web server.");
        DrawModeChoice(
            "Local + Web",
            SetupMode.LocalAndWeb,
            "Show the in-game TTSL window and publish snapshots to the configured web server.");
        DrawModeChoice(
            "Web only",
            SetupMode.WebOnly,
            "Publish snapshots to the web server while keeping the in-game HUD hidden.");
    }

    private void DrawModeChoice(string label, SetupMode mode, string description)
    {
        if (UiGui.RadioButton(label, draft!.Mode == mode))
            draft.Mode = mode;

        ImGui.Indent();
        UiGui.TextDisabled(description);
        ImGui.Unindent();
        ImGui.Spacing();
    }

    private void DrawPanelsStep()
    {
        DrawHeading("Choose the local HUD details you want ready");
        UiGui.TextWrapped("These choices also control which sections are included when local HUD data is published.");
        ImGui.Spacing();

        var labels = new[] { "Condition panel", "Repair summary", "Party status list", "Party radar", "Krangle displayed names", "DTR status entry" };
        using var controls = MaterialControls.Push(MaterialControlContext.Toolbar);
        var minimum = labels.Max(label => MaterialText.Measure(UiText.T(label)).X) + ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X;
        var columns = ImGui.GetContentRegionAvail().X >= minimum * 2 + 12 * MaterialTheme.Metrics.Scale ? 2 : 1;
        var idRoot = ImGui.GetID("");
        if (!ImGui.BeginTable("##TTSLSetupPanels", columns, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoSavedSettings)) return;
        ImGuiP.PushOverrideID(idRoot);
        try
        {
            ImGui.TableNextColumn(); DrawCheckbox(labels[0], ref draft!.ShowConditionPanel);
            ImGui.TableNextColumn(); DrawCheckbox(labels[1], ref draft.ShowRepairSummary);
            ImGui.TableNextColumn(); DrawCheckbox(labels[2], ref draft.ShowPartyStatus);
            ImGui.TableNextColumn(); DrawCheckbox(labels[3], ref draft.ShowPartyRadar);
            ImGui.TableNextColumn(); DrawCheckbox(labels[4], ref draft.KrangleEnabled);
            ImGui.TableNextColumn(); DrawCheckbox(labels[5], ref draft.DtrBarEnabled);
        }
        finally { ImGui.PopID(); ImGui.EndTable(); }
    }

    private void DrawRemoteAndReviewStep()
    {
        var usesRemote = draft!.Mode != SetupMode.LocalHud;

        DrawHeading("Remote server and review");
        UiGui.TextWrapped(usesRemote
            ? "Confirm the web server address and copy the existing launch command if you need to start the local server."
            : "Local HUD mode does not publish snapshots. The existing remote URL is preserved for later.");
        ImGui.Spacing();

        ImGui.BeginDisabled(!usesRemote);
        var remoteUrl = draft.RemoteServerUrl;
        ImGui.SetNextItemWidth(390f);
        if (UiGui.InputText("Server URL", ref remoteUrl, 256))
            draft.RemoteServerUrl = remoteUrl;

        var launchCommand = plugin.GetSuggestedServerLaunchCommand();
        ImGui.SetNextItemWidth(390f);
        UiGui.InputText("Launch command", ref launchCommand, 1024, ImGuiInputTextFlags.ReadOnly);
        ImGui.SameLine();
        if (UiGui.SmallButton("Copy"))
        {
            ImGui.SetClipboardText(launchCommand);
            Plugin.Log.Information("[TTSL] Copied server launch command from setup wizard.");
        }
        ImGui.EndDisabled();

        ImGui.Spacing();
        DrawHeading("Review");
        UiGui.BulletText(UiText.F("Mode: {0}", UiText.T(GetModeName(draft.Mode))));
        UiGui.BulletText(UiText.F("Condition panel: {0}", UiText.T(OnOff(draft.ShowConditionPanel))));
        UiGui.BulletText(UiText.F("Repair summary: {0}", UiText.T(OnOff(draft.ShowRepairSummary))));
        UiGui.BulletText(UiText.F("Party status: {0}", UiText.T(OnOff(draft.ShowPartyStatus))));
        UiGui.BulletText(UiText.F("Party radar: {0}", UiText.T(OnOff(draft.ShowPartyRadar))));
        UiGui.BulletText(UiText.F("Krangle names: {0}", UiText.T(OnOff(draft.KrangleEnabled))));
        UiGui.BulletText(UiText.F("DTR entry: {0}", UiText.T(OnOff(draft.DtrBarEnabled))));
        if (usesRemote)
        {
            var displayedUrl = string.IsNullOrWhiteSpace(draft.RemoteServerUrl)
                ? "http://127.0.0.1:6942"
                : draft.RemoteServerUrl.Trim();
            UiGui.BulletText($"Server: {displayedUrl}");
        }
    }

    private void DrawNavigation()
    {
        using var controls = MaterialControls.Push(MaterialControlContext.Toolbar);
        var scale = MaterialTheme.Metrics.Scale;
        var height = 27 * scale;
        var gap = ImGui.GetStyle().ItemSpacing.X;
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        var forward = step < 2 ? "Next" : "Finish";
        var forwardWidth = ButtonWidth(forward);
        var backWidth = step > 0 ? ButtonWidth("Back") : 0;
        if (UiGui.Button("Cancel", new Vector2(ButtonWidth("Cancel"), height)))
        {
            DismissFirstRunIfNeeded();
            ResetDraft();
            IsOpen = false;
            return;
        }

        if (step > 0)
        {
            PositionButton(backWidth + gap + forwardWidth);
            if (UiGui.Button("Back", new Vector2(backWidth, height)))
            {
                step--;
                finishError = string.Empty;
                return;
            }
        }

        PositionButton(forwardWidth);
        using var primary = new MaterialStyleScope();
        primary.Color(ImGuiCol.Button, MaterialTheme.Current.Colors.PrimaryContainer);
        if (step < 2)
        {
            if (UiGui.Button("Next", new Vector2(forwardWidth, height)))
            {
                step++;
                finishError = string.Empty;
            }

            return;
        }

        if (!UiGui.Button("Finish", new Vector2(forwardWidth, height)))
            return;

        var completed = draft!;
        var overlayEnabled = completed.Mode != SetupMode.WebOnly;
        var remoteEnabled = completed.Mode != SetupMode.LocalHud;
        if (!plugin.ApplySetupWizardSettings(
                accountId,
                overlayEnabled,
                remoteEnabled,
                completed.RemoteServerUrl,
                completed.ShowConditionPanel,
                completed.ShowRepairSummary,
                completed.ShowPartyStatus,
                completed.ShowPartyRadar,
                completed.KrangleEnabled,
                completed.DtrBarEnabled))
        {
            finishError = "The active account changed. Reopen the wizard and review that account's settings.";
            return;
        }

        dismissFirstRunOnClose = false;
        ResetDraft();
        IsOpen = false;

        float ButtonWidth(string label) => Math.Max(82 * scale,
            MaterialText.Measure(UiText.T(label)).X + 2 * ImGui.GetStyle().FramePadding.X);

        void PositionButton(float width)
        {
            var extra = right - ImGui.GetItemRectMax().X - width;
            if (extra >= gap) ImGui.SameLine(0, extra);
            else if (width <= ImGui.GetContentRegionAvail().X)
                ImGui.SetCursorScreenPos(new Vector2(right - width, ImGui.GetCursorScreenPos().Y));
        }
    }

    private void DismissFirstRunIfNeeded()
    {
        if (!dismissFirstRunOnClose || string.IsNullOrWhiteSpace(accountId))
            return;

        plugin.DismissSetupWizard(accountId);
        dismissFirstRunOnClose = false;
    }

    private void ResetDraft()
    {
        draft = null;
        accountId = string.Empty;
        finishError = string.Empty;
        step = 0;
    }

    private static void DrawCheckbox(string label, ref bool value)
        => UiGui.Checkbox(label, ref value);

    private static void DrawHeading(string text)
    {
        if (!TtslPresentation.HasMaterial) { UiGui.Text(text); return; }
        ImGui.PushTextWrapPos(0);
        MaterialSkin.Heading(UiText.T(text));
        ImGui.PopTextWrapPos();
    }

    private static string OnOff(bool value)
        => value ? "On" : "Off";

    private static string GetModeName(SetupMode mode)
        => mode switch
        {
            SetupMode.LocalAndWeb => "Local + Web",
            SetupMode.WebOnly => "Web only",
            _ => "Local HUD",
        };
}
