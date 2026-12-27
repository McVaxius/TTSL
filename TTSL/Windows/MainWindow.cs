using System;
using TTSL.Ui;
using AethertekUI;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;

namespace TTSL.Windows;

public sealed class MainWindow : PositionedWindow, IDisposable
{
    private const int MaxMana = 10000;

    private readonly Plugin plugin;

    public MainWindow(Plugin plugin)
        : base(plugin, $"{PluginInfo.DisplayName}##TTSLMain")
    {
        this.plugin = plugin;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(540f, 360f),
            MaximumSize = new Vector2(2200f, 1800f),
        };
        Size = plugin.Configuration.UiCompact ? new Vector2(660, 1080) : new Vector2(1480, 668);
        SizeCondition = ImGuiCond.FirstUseEver;
        TitleBarButtons.Add(new()
        {
            Icon = FontAwesomeIcon.Cog, Priority = 0, IconOffset = new(2, 1),
            Click = button => { if (button == ImGuiMouseButton.Left) plugin.ToggleConfigUi(); },
            ShowTooltip = () => UiGui.SetTooltip("Settings"),
        });
        TitleBarButtons.Add(new()
        {
            Icon = FontAwesomeIcon.Wrench, Priority = -10, IconOffset = new(2, 1),
            Click = button => { if (button == ImGuiMouseButton.Left) plugin.OpenSetupWizard(); },
            ShowTooltip = () => UiGui.SetTooltip("Open the guided local/web HUD setup."),
        });
        TitleBarButtons.Add(new()
        {
            Icon = FontAwesomeIcon.Desktop, Priority = -20, IconOffset = new(2, 1),
            Click = button => { if (button == ImGuiMouseButton.Left) plugin.SetOverlayEnabled(!plugin.Configuration.OverlayEnabled, "main window"); },
            ShowTooltip = () => MaterialText.SetTooltip(UiText.T("HUD") + ": " + UiText.T(plugin.Configuration.OverlayEnabled ? "Enabled" : "Disabled")),
        });
    }

    public void Dispose()
    {
    }

    public override void PostDraw()
    {
        base.PostDraw();
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "0.0.0.0";
        UiGui.ImageTitleWithStatus(this, PluginInfo.DisplayName + " " + version, plugin.OriginalIcon, status: plugin.TitlebarStatus);
    }

    public override void Draw()
    {
        BeginMaterialContent();
        using var structuralBackgrounds = MaterialSkin.StructuralBackgroundStyle();
        WindowMotion.DrawChrome();
        var cfg = plugin.Configuration;
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "0.0.0.0";
        var player = Plugin.ObjectTable.LocalPlayer;


        DrawHeader(version);
        if (MaterialTheme.Current.IsLcars) plugin.Appearance.DrawSelector();
        DrawToolbar(cfg);

        ImGui.Separator();

        if (player == null)
        {
            UiGui.TextDisabled("Local player is not available yet.");
            if (MaterialTheme.Current.IsLcars) MaterialLcars.Footer("TTSL");
            FinalizePendingWindowPlacement();
            return;
        }

        var snapshots = BuildPartySnapshots(player);

        var wide = ImGui.GetContentRegionAvail().X >= 900 * MaterialTheme.Metrics.Scale;
        if (ImGui.BeginTable("##TTSLMainLayout", wide ? 2 : 1, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.NoSavedSettings))
        {
            ImGui.TableSetupColumn("Snapshot", ImGuiTableColumnFlags.WidthStretch, .405f);
            if (wide) ImGui.TableSetupColumn("Party", ImGuiTableColumnFlags.WidthStretch, .595f);
            ImGui.TableNextColumn();
            Panel(() => DrawPlayerPanel(player), 163);
            DrawConditionAndEquipment(cfg);
            if (wide)
            {
                Panel(DrawRemoteHudPanel, 218);
                ImGui.TableNextColumn();
            }
            if (cfg.ShowPartyStatus) Panel(() => DrawPartyPanel(snapshots), 78 + 31 * Math.Max(1, snapshots.Count));
            if (cfg.ShowPartyRadar) Panel(() => DrawRadarPanel(player, snapshots, wide), wide ? 310 : 216);
            if (!wide) Panel(DrawRemoteHudPanel, 218);
            ImGui.EndTable();
        }

        FinalizePendingWindowPlacement();
        if (MaterialTheme.Current.IsLcars) MaterialLcars.Footer("TTSL");
    }

    private void DrawHeader(string version)
    {
        if (MaterialTheme.Current.IsLcars)
        {
            using (UiText.Font(plugin.Configuration.UiCompact ? UiFontRole.CompactTitle : UiFontRole.Title)) MaterialLcars.Header(PluginInfo.DisplayName);
            UiGui.TextDisabled("TTSL " + version);
            if (UiGui.SmallButton("Ko-fi")) Process.Start(new ProcessStartInfo { FileName = PluginInfo.SupportUrl, UseShellExecute = true });
            ImGui.SameLine(); if (UiGui.SmallButton("Discord")) Process.Start(new ProcessStartInfo { FileName = PluginInfo.DiscordUrl, UseShellExecute = true });
            if (ImGui.IsItemHovered()) UiGui.SetTooltip(PluginInfo.DiscordFeedbackNote);
            return;
        }
        var scale=MaterialTheme.Metrics.Scale; var start=ImGui.GetCursorScreenPos();
        var icon = plugin.OriginalIcon;
        var imageMin = start + new Vector2(0, 4) * scale;
        MaterialCanvas.DrawImage(ImGui.GetWindowDrawList(), icon.Handle, icon.Size,
            imageMin, imageMin + new Vector2(44 * scale));
        ImGui.SetCursorScreenPos(start+new Vector2(62,6)*scale);
        using(UiText.Font(plugin.Configuration.UiCompact?UiFontRole.CompactTitle:UiFontRole.Title)) MaterialText.Text(PluginInfo.DisplayName);
        ImGui.SameLine(); UiGui.TextDisabled("TTSL "+version);
        var right=ImGui.GetCursorScreenPos().X+ImGui.GetContentRegionAvail().X;
        var toolbarWidth = MathF.Ceiling(MaterialText.Measure(UiText.T("Ko-fi")).X
            + MaterialText.Measure(UiText.T("Discord")).X + 4 * ImGui.GetStyle().FramePadding.X + ImGui.GetStyle().ItemSpacing.X) + scale;
        var single=right-ImGui.GetItemRectMax().X>toolbarWidth+ImGui.GetStyle().ItemSpacing.X;
        var headerHeight = MathF.Max(48 * scale, ImGui.GetItemRectMax().Y - start.Y);
        ImGui.SetCursorScreenPos(single ? new Vector2(right-toolbarWidth,start.Y+8*scale) : start + new Vector2(0, headerHeight));
        if(UiGui.SmallButton("Ko-fi")) Process.Start(new ProcessStartInfo{FileName=PluginInfo.SupportUrl,UseShellExecute=true});
        ImGui.SameLine(); if(UiGui.SmallButton("Discord")) Process.Start(new ProcessStartInfo{FileName=PluginInfo.DiscordUrl,UseShellExecute=true});
        if(ImGui.IsItemHovered()) UiGui.SetTooltip(PluginInfo.DiscordFeedbackNote);
        ImGui.SetCursorScreenPos(start + new Vector2(0, single ? headerHeight : Math.Max(headerHeight, ImGui.GetCursorScreenPos().Y - start.Y)));
    }

    private static void Panel(Action draw,float logicalHeight) => TtslPresentation.Panel(draw, logicalHeight);

    private void DrawToolbar(Configuration cfg)
    {
        using var actionFont = UiText.Font(UiFontRole.BodyStrong);
        using var actions = MaterialControls.Push(MaterialControlContext.Toolbar);
        var scale = MaterialTheme.Metrics.Scale;
        var height = 33 * scale;
        var available = ImGui.GetContentRegionAvail().X;
        var right = ImGui.GetCursorScreenPos().X + available;
        var gap = ImGui.GetStyle().ItemSpacing.X;
        var minimums = new[] { "HUD", "DTR", "Krangle", "Enumerate", "Setup", "Settings" }
            .Select((label, index) => index < 4
                ? Math.Max(MaterialText.Measure(UiGui.ToggleActionCaption(label, false)).X, MaterialText.Measure(UiGui.ToggleActionCaption(label, true)).X)
                : MaterialText.Measure(UiText.T(label)).X + ImGui.GetStyle().FramePadding.X * 2)
            .Select(width => MathF.Ceiling(width + 12 * scale)).ToArray();
        var minimumTotal = minimums.Sum() + gap * (minimums.Length - 1);
        var slot = Math.Clamp(MathF.Floor((available - gap * 5) / 6), 0, 128 * scale);
        var expanded = minimumTotal <= available && minimums.Max() > slot ? Math.Max(0, (available - minimumTotal) / 6) : 0;
        var widths = minimums.Select(minimum => expanded > 0 ? MathF.Floor(minimum + expanded) : Math.Max(minimum, slot)).ToArray();
        var enabled = cfg.OverlayEnabled;
        if (UiGui.ToggleAction("HUD", ref enabled, new Vector2(widths[0], height)))
            plugin.SetOverlayEnabled(enabled, "main window");

        Flow(widths[1]);
        var dtrEnabled = cfg.DtrBarEnabled;
        if (UiGui.ToggleAction("DTR", ref dtrEnabled, new Vector2(widths[1], height)))
        {
            cfg.DtrBarEnabled = dtrEnabled;
            plugin.SaveConfiguration();
        }
        if (ImGui.IsItemHovered())
            UiGui.SetTooltip("Show TTSL status in the server info bar.");

        Flow(widths[2]);
        var krangleEnabled = cfg.KrangleEnabled;
        if (UiGui.ToggleAction("Krangle", ref krangleEnabled, new Vector2(widths[2], height)))
            plugin.SetKrangleEnabled(krangleEnabled, "main window");
        if (ImGui.IsItemHovered())
            UiGui.SetTooltip("Obfuscate displayed player names for screenshots.");

        Flow(widths[3]);
        var enumeratePartyMembers = cfg.EnumeratePartyMembers;
        if (UiGui.ToggleAction("Enumerate", ref enumeratePartyMembers, new Vector2(widths[3], height)))
        {
            cfg.EnumeratePartyMembers = enumeratePartyMembers;
            plugin.SaveConfiguration();
        }
        if (ImGui.IsItemHovered())
            UiGui.SetTooltip("Use party slot numbers on the radar.");

        Flow(widths[4]);
        if (UiGui.Button("Setup", new Vector2(widths[4], height)))
            plugin.OpenSetupWizard();
        if (ImGui.IsItemHovered())
            UiGui.SetTooltip("Open the guided local/web HUD setup.");

        Flow(widths[5]);
        if (UiGui.Button("Settings", new Vector2(widths[5], height)))
            plugin.ToggleConfigUi();

        const string commands = "/ttsl ws | /ttsl j";
        var commandsWidth = MaterialText.Measure(commands).X;
        if (!Flow(commandsWidth) && commandsWidth < available)
            ImGui.SetCursorScreenPos(new Vector2(right - commandsWidth, ImGui.GetCursorScreenPos().Y));
        MaterialText.TextDisabled(commands);

        bool Flow(float nextWidth)
        {
            var fits = ImGui.GetItemRectMax().X + gap + nextWidth <= right;
            if (fits) ImGui.SameLine();
            return fits;
        }
    }

    private void DrawPlayerPanel(ICharacter player)
    {
        Heading("Snapshot");
        using var metricRows = MetricRows();
        if (ImGui.BeginTable("##TTSLCoreMetrics", 2, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoSavedSettings))
        {
            DrawMetricCell("Character", plugin.GetDisplayName(player.Name.TextValue));
            var territoryId = Plugin.ClientState.TerritoryType;
            DrawMetricCell("Area", AreaDisplay(plugin.GetResolvedTerritoryName(territoryId), territoryId));
            DrawMetricCell("Position (X, Y, Z)", string.Format(UiText.Current.Culture, "{0:F1}, {1:F1}, {2:F1}", player.Position.X, player.Position.Y, player.Position.Z));
            DrawMetricCell("Party Size", Plugin.PartyList.Length.ToString(UiText.Current.Culture));
            DrawResourceMeter("HP", player.MaxHp > 0 ? player.CurrentHp / (float)player.MaxHp : 0, GetPercentText(player.CurrentHp, player.MaxHp));
            DrawResourceMeter("MP", player.CurrentMp / (float)MaxMana, string.Format(UiText.Current.Culture, "{0:N0} / {1:N0}", player.CurrentMp, MaxMana));
            ImGui.EndTable();
        }
    }

    private static void DrawResourceMeter(string label, float value, string display)
    {
        ImGui.TableNextColumn();
        var width = ImGui.GetContentRegionAvail().X;
        var labelWidth = MaterialText.Measure(UiText.T(label)).X;
        UiGui.TextDisabled(label);
        var gap = ImGui.GetStyle().ItemSpacing.X;
        if (width >= labelWidth + gap + MaterialText.Measure(display).X + 12 * MaterialTheme.Metrics.Scale)
            ImGui.SameLine();
        using var meter = new MaterialStyleScope();
        meter.Color(ImGuiCol.PlotHistogram, MaterialTheme.Current.Colors.PrimaryContainer);
        ImGui.ProgressBar(value, new Vector2(-1, 21 * MaterialTheme.Metrics.Scale), display);
    }
    private static void Heading(string text)
    {
        if (MaterialTheme.Current.IsLcars) { using (UiText.Font(UiFontRole.PluginName)) MaterialLcars.PanelHeading(UiText.T(text)); return; }
        if (TtslPresentation.HasMaterial) { using (UiText.Font(UiFontRole.PluginName)) MaterialSkin.Heading(UiText.T(text)); return; }
        using (UiText.Font(UiFontRole.BodyStrong)) UiGui.TextWrapped(text);
    }

    private static string AreaDisplay(string? resolvedName, uint territoryId)
        => resolvedName ?? UiText.T("Area") + " " + territoryId.ToString(UiText.Current.Culture);

    internal static string CurrentAccountDisplay(string account)
        => account == "Unavailable" ? UiText.T("Unavailable") : account;

    private static MaterialStyleScope MetricRows()
    {
        var scope = new MaterialStyleScope();
        scope.Style(ImGuiStyleVar.CellPadding, new Vector2(ImGui.GetStyle().CellPadding.X, (TtslPresentation.Compact ? 2 : 3) * MaterialTheme.Metrics.Scale));
        return scope;
    }

    private void DrawRemoteHudPanel()
    {
        var cfg = plugin.Configuration;
        var publisher = plugin.RemoteHudPublisher;
        var width = ImGui.GetContentRegionAvail().X;
        Heading("Remote HUD");
        var buttonWidth = MaterialText.Measure(UiText.T("Open Web HUD")).X + ImGui.GetStyle().FramePadding.X * 2;
        var remaining = width - ImGui.GetItemRectSize().X - buttonWidth;
        if (remaining >= ImGui.GetStyle().ItemSpacing.X) ImGui.SameLine(0, remaining);
        if (UiGui.SmallButton("Open Web HUD")) plugin.OpenRemoteViewer();
        if (ImGui.IsItemHovered()) UiGui.SetTooltip("Open the Python remote HUD in your default browser.");

        using var metricRows = MetricRows();
        if (ImGui.BeginTable("##TTSLRemoteMetrics", 2, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoSavedSettings))
        {
            DrawMetricCell("State", UiText.T(GetRemoteStateText(cfg, publisher)));
            DrawMetricCell("Last OK", publisher.LastSuccessUtc.HasValue
                ? publisher.LastSuccessUtc.Value.ToLocalTime().ToString("T",UiText.Current.Culture)
                : UiText.T("None"));
            DrawMetricCell("Server", cfg.RemoteServerUrl);
            DrawMetricCell("Update Cadence", string.Format(UiText.Current.Culture,"{0:N0} ms / {1:N0} ms",Math.Max(100,cfg.RemotePositionIntervalMs),Math.Max(500,cfg.RemoteFullSnapshotIntervalMs)));
            DrawMetricCell("Client", publisher.LastCharacterKey == null ? UiText.T("Waiting") : plugin.GetDisplayName(publisher.LastCharacterKey));
            DrawMetricCell("Account", publisher.LastAccountId ?? CurrentAccountDisplay(plugin.GetCurrentAccountId()));
            ImGui.EndTable();
        }
        ImGui.Separator();
        var flags = new[] { ("Web Text", cfg.AllowWebEchoCommands), ("Shot", cfg.AllowWebScreenshotRequests),
            ("CCTV", cfg.AllowWebCctvStreaming), ("FB", cfg.EnablePluginFullBodyFallback) };
        var flagWidth = flags.Max(flag => MaterialText.Measure(UiGui.ToggleActionCaption(flag.Item1, flag.Item2)).X) + 20 * MaterialTheme.Metrics.Scale;
        var columns = width >= flagWidth * 4 ? 4 : width >= flagWidth * 2 ? 2 : 1;
        if (ImGui.BeginTable("##TTSLRemotePermissions", columns, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoSavedSettings))
        {
            foreach (var (label, enabled) in flags)
            {
                ImGui.TableNextColumn();
                MaterialText.TextWrapped(UiGui.ToggleActionCaption(label, enabled));
            }
            ImGui.EndTable();
        }

        if (!string.IsNullOrWhiteSpace(publisher.LastError))
            UiGui.TextColored(new Vector4(1f, 0.55f, 0.4f, 1f), $"Last error: {publisher.LastError}");
    }

    private void DrawConditionAndEquipment(Configuration cfg)
    {
        if (!cfg.ShowConditionPanel && !cfg.ShowRepairSummary) return;
        var pair = cfg.ShowConditionPanel && cfg.ShowRepairSummary && ImGui.GetContentRegionAvail().X >= 500 * MaterialTheme.Metrics.Scale;
        if (!ImGui.BeginTable("##TTSLLocalDetails", pair ? 2 : 1, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoSavedSettings)) return;
        try
        {
            if (cfg.ShowConditionPanel)
            {
                ImGui.TableNextColumn();
                Panel(DrawConditionPanel, 90);
            }
            if (cfg.ShowRepairSummary)
            {
                ImGui.TableNextColumn();
                Panel(DrawRepairPanel, 90);
            }
        }
        finally { ImGui.EndTable(); }
    }

    private void DrawConditionPanel()
    {
        Heading("Conditions");
        if (ImGui.BeginTable("##TTSLConditions", 3, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoSavedSettings))
        {
            DrawConditionCell("Combat", Plugin.Condition[ConditionFlag.InCombat]);
            DrawConditionCell("Duty", Plugin.Condition[ConditionFlag.BoundByDuty] || Plugin.Condition[ConditionFlag.BoundByDuty56]);
            DrawConditionCell("Queue", Plugin.Condition[ConditionFlag.WaitingForDutyFinder]);
            DrawConditionCell("Mount", Plugin.Condition[ConditionFlag.Mounted]);
            DrawConditionCell("Cast", Plugin.Condition[ConditionFlag.Casting]);
            DrawConditionCell("Dead", Plugin.Condition[ConditionFlag.Unconscious]);
            ImGui.EndTable();
        }
    }

    private void DrawRepairPanel()
    {
        var summary = plugin.GetRepairSummary();
        Heading("Equipment");
        if (!summary.MinCondition.HasValue)
        {
            UiGui.TextDisabled("Durability unavailable.");
            return;
        }

        using var metricRows = MetricRows();
        if (ImGui.BeginTable("##TTSLRepair", 3, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoSavedSettings))
        {
            DrawMetricCell("Min", summary.MinCondition.Value.ToString("0",UiText.Current.Culture)+"%");
            DrawMetricCell("Avg", summary.AverageCondition.ToString("0",UiText.Current.Culture)+"%");
            DrawMetricCell("Slots", summary.EquippedCount.ToString(UiText.Current.Culture));
            ImGui.EndTable();
        }
    }

    private static void DrawPartyPanel(IReadOnlyList<PartySnapshot> snapshots)
    {
        Heading("Party");

        if (snapshots.Count == 0)
        {
            UiGui.TextDisabled("No party members detected.");
            return;
        }

        using var tightRows = MaterialTable.PushTightRows();
        if (ImGui.BeginTable("##TTSLPartyTable", 5, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.RowBg | ImGuiTableFlags.NoSavedSettings))
        {
            var scale = MaterialTheme.Metrics.Scale;
            ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthFixed, 32 * scale);
            ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthStretch, 5f);
            ImGui.TableSetupColumn("Job", ImGuiTableColumnFlags.WidthStretch, 1.4f);
            ImGui.TableSetupColumn("HP", ImGuiTableColumnFlags.WidthStretch, 1.15f);
            ImGui.TableSetupColumn("Dist", ImGuiTableColumnFlags.WidthStretch, 1.15f);
            UiGui.TableHeadersRow(25 * scale);

            foreach (var snapshot in snapshots)
            {
                ImGui.TableNextRow(ImGuiTableRowFlags.None, 31 * scale);

                ImGui.TableSetColumnIndex(0);
                UiGui.TextUnformatted(snapshot.SlotText);

                ImGui.TableSetColumnIndex(1);
                MaterialText.Text(snapshot.DisplayName);

                ImGui.TableSetColumnIndex(2);
                DrawJob(snapshot.Job);

                ImGui.TableSetColumnIndex(3);
                UiGui.TextUnformatted(snapshot.HpText);

                ImGui.TableSetColumnIndex(4);
                UiGui.TextUnformatted(snapshot.DistanceText);
            }

            ImGui.EndTable();
        }
    }

    private static void DrawJob(string job)
    {
        var s=MaterialTheme.Metrics.Scale;var p=ImGui.GetCursorScreenPos();var dl=ImGui.GetWindowDrawList();
        if(job is "GLA" or "MRD" or "PLD" or "WAR" or "DRK" or "GNB")
            MaterialIcons.Draw(MaterialIcon.Shield,p,22*s,new Vector4(.18f,.52f,1,1));
        else if(job is "CNJ" or "WHM" or "SCH" or "AST" or "SGE")
        {
            var color=MaterialCanvas.Color(new Vector4(.2f,.82f,.34f,1));
            dl.AddLine(p+new Vector2(11,1)*s,p+new Vector2(11,21)*s,color,5*s);
            dl.AddLine(p+new Vector2(1,11)*s,p+new Vector2(21,11)*s,color,5*s);
        }
        else if(job is "ARC" or "BRD" or "MCH" or "DNC")
        {
            var color=MaterialCanvas.Color(new Vector4(1,.75f,.19f,1));
            dl.PathLineTo(p+new Vector2(3,2)*s);dl.PathBezierCubicCurveTo(p+new Vector2(21,3)*s,p+new Vector2(21,19)*s,p+new Vector2(3,20)*s);dl.PathStroke(color,ImDrawFlags.None,2*s);
            dl.AddLine(p+new Vector2(3,2)*s,p+new Vector2(3,20)*s,color,s);dl.AddLine(p+new Vector2(1,18)*s,p+new Vector2(20,3)*s,color,2*s);
        }
        else if(job is "PGL" or "LNC" or "ROG" or "THM" or "ACN" or "MNK" or "DRG" or "NIN" or "SAM" or "RPR" or "VPR" or "BLM" or "SMN" or "RDM" or "PCT" or "BLU")
        {
            var color=MaterialCanvas.Color(new Vector4(1,.3f,.36f,1));
            dl.AddLine(p+new Vector2(3,19)*s,p+new Vector2(19,3)*s,color,4*s);dl.AddLine(p+new Vector2(3,12)*s,p+new Vector2(10,19)*s,color,2*s);
        }
        else { MaterialText.Text(job);return; }
        ImGui.SetCursorScreenPos(p+new Vector2(32*s,0));MaterialText.Text(job);
    }

    private void DrawRadarPanel(ICharacter localPlayer, IReadOnlyList<PartySnapshot> snapshots, bool wide)
    {
        Heading("Party Radar");
        var inCombat = Plugin.Condition[ConditionFlag.InCombat];
        var spanWidth = MathF.Max(5f, inCombat
            ? plugin.Configuration.RadarCombatWidthYalms
            : plugin.Configuration.RadarOutOfCombatWidthYalms);
        var spanHeight = MathF.Max(5f, inCombat
            ? plugin.Configuration.RadarCombatHeightYalms
            : plugin.Configuration.RadarOutOfCombatHeightYalms);
        var radarMode = inCombat ? "combat" : "travel";
        UiGui.TextDisabled(UiText.F("Showing {0:F0}y x {1:F0}y ({2}).",spanWidth,spanHeight,UiText.T(radarMode)));

        var availableWidth = MathF.Max(1, ImGui.GetContentRegionAvail().X);
        var ratio=Math.Clamp(plugin.Configuration.RadarBoxSizePixels/160f,.6f,2f);
        var canvasSize = new Vector2(availableWidth, (wide ? 236 : 138) * ratio * MaterialTheme.Metrics.Scale);
        var drawList = ImGui.GetWindowDrawList();
        var topLeft = ImGui.GetCursorScreenPos();
        var bottomRight = topLeft + canvasSize;
        var center = topLeft + (canvasSize / 2f);
        var halfSpanWidth = spanWidth / 2f;
        var halfSpanHeight = spanHeight / 2f;
        var radius = canvasSize / 2f - new Vector2(16f);

        drawList.AddRectFilled(topLeft, bottomRight, MaterialCanvas.Color(MaterialTheme.Current.Colors.SurfaceContainerLowest), 6f);
        drawList.AddRect(topLeft, bottomRight, MaterialCanvas.Color(MaterialTheme.Current.Colors.OutlineVariant), 6f);
        drawList.AddLine(new Vector2(center.X, topLeft.Y + 6f), new Vector2(center.X, bottomRight.Y - 6f), MaterialCanvas.Color(MaterialTheme.Current.Colors.OutlineVariant));
        drawList.AddLine(new Vector2(topLeft.X + 6f, center.Y), new Vector2(bottomRight.X - 6f, center.Y), MaterialCanvas.Color(MaterialTheme.Current.Colors.OutlineVariant));
        var compass=MaterialCanvas.Color(MaterialTheme.Current.Colors.OnSurface);var north=MaterialText.Measure("N");var east=MaterialText.Measure("E");
        MaterialText.AddText(drawList,new Vector2(center.X-north.X*.5f,topLeft.Y+2),compass,"N");
        MaterialText.AddText(drawList,new Vector2(center.X-north.X*.5f,bottomRight.Y-north.Y-2),compass,"S");
        MaterialText.AddText(drawList,new Vector2(topLeft.X+2,center.Y-north.Y*.5f),compass,"W");
        MaterialText.AddText(drawList,new Vector2(bottomRight.X-east.X-2,center.Y-north.Y*.5f),compass,"E");
        drawList.AddCircle(center, 4f, ImGui.GetColorU32(new Vector4(0.4f, 1f, 0.5f, 1f)), 16, 2f);

        foreach (var snapshot in snapshots)
        {
            if (snapshot.Character == null || snapshot.Character.Address == localPlayer.Address)
                continue;

            var relative = snapshot.Character.Position - localPlayer.Position;
            var normalized = new Vector2(relative.X / halfSpanWidth, relative.Z / halfSpanHeight);
            normalized = Vector2.Clamp(normalized, new Vector2(-1f, -1f), new Vector2(1f, 1f));
            var dotPosition = center + new Vector2(normalized.X * radius.X, normalized.Y * radius.Y);

            drawList.AddCircleFilled(dotPosition, 4f, ImGui.GetColorU32(new Vector4(1f, 0.7f, 0.2f, 1f)));
            var labelSize = MaterialText.Measure(snapshot.RadarLabel);
            var labelMinimum = topLeft + new Vector2(4f);
            var labelMaximum = Vector2.Max(labelMinimum, bottomRight - labelSize - new Vector2(4f));
            var labelPosition = Vector2.Clamp(dotPosition + new Vector2(6f, -8f), labelMinimum, labelMaximum);
            drawList.PushClipRect(topLeft, bottomRight, true);
            MaterialText.AddText(drawList,labelPosition, MaterialCanvas.Color(MaterialTheme.Current.Colors.OnSurface), snapshot.RadarLabel);
            drawList.PopClipRect();
        }

        ImGui.Dummy(canvasSize);
    }

    private List<PartySnapshot> BuildPartySnapshots(ICharacter localPlayer)
    {
        var snapshots = new List<PartySnapshot>();

        for (var i = 0; i < Plugin.PartyList.Length; i++)
        {
            var member = Plugin.PartyList[i];
            if (member == null)
                continue;

            var originalName = member.Name.TextValue;
            if (string.IsNullOrWhiteSpace(originalName))
                continue;

            var foundCharacter = FindPartyCharacter(member.Address, originalName);
            var job = member.ClassJob.IsValid ? member.ClassJob.Value.Abbreviation.ToString() : "UNK";
            var slotNumber = i + 1;
            var displayName = plugin.GetDisplayName(originalName);
            var radarLabel = plugin.Configuration.EnumeratePartyMembers ? slotNumber.ToString() : displayName;
            var hpText = foundCharacter == null
                ? "off"
                : GetPercentText(foundCharacter.CurrentHp, foundCharacter.MaxHp);
            var distanceText = foundCharacter == null
                ? "--"
                : Vector3.Distance(localPlayer.Position, foundCharacter.Position).ToString("F1",UiText.Current.Culture)+"y";

            snapshots.Add(new PartySnapshot
            {
                Character = foundCharacter,
                SlotText = slotNumber.ToString(UiText.Current.Culture),
                DisplayName = displayName,
                Job = job,
                HpText = hpText,
                DistanceText = distanceText,
                RadarLabel = radarLabel,
            });
        }

        return snapshots;
    }

    private static void DrawMetricCell(string label, string value)
    {
        ImGui.TableNextColumn();
        UiGui.TextDisabled(label);
        MaterialText.TextWrapped(value);
    }

    private static void DrawConditionCell(string label, bool active)
    {
        ImGui.TableNextColumn();
        var scale = MaterialTheme.Metrics.Scale;
        var ink = active ? new Vector4(0.35f, 0.95f, 0.45f, 1f) : MaterialTheme.Current.Colors.Outline;
        var pos = ImGui.GetCursorScreenPos();
        ImGui.GetWindowDrawList().AddCircleFilled(pos + new Vector2(4 * scale, ImGui.GetTextLineHeight() * .5f), 3 * scale, MaterialCanvas.Color(ink));
        ImGui.Dummy(new Vector2(8 * scale, ImGui.GetTextLineHeight()));
        ImGui.SameLine(0, 4 * scale);
        UiGui.TextWrapped(label);
        if (ImGui.IsItemHovered()) UiGui.SetTooltip(active ? "Yes" : "No");
    }

    private static string GetPercentText(long current, long max)
    {
        if (max <= 0)
            return "--";

        return ((current/(float)max)*100f).ToString("0",UiText.Current.Culture)+"%";
    }

    private static string GetRemoteStateText(Configuration cfg, Services.RemoteHudPublisherService publisher)
    {
        if (!cfg.RemoteServerEnabled)
            return "Disabled";

        if (!string.IsNullOrWhiteSpace(publisher.LastError))
            return "Publish failed";

        if (publisher.LastSuccessUtc.HasValue)
            return "Live";

        return publisher.StatusText;
    }

    private static ICharacter? FindPartyCharacter(nint memberAddress, string name)
    {
        if (memberAddress != 0)
        {
            var addressMatch = Plugin.ObjectTable
                .OfType<ICharacter>()
                .FirstOrDefault(obj => obj.Address == memberAddress);
            if (addressMatch != null)
                return addressMatch;
        }

        return Plugin.ObjectTable
            .OfType<ICharacter>()
            .FirstOrDefault(obj => string.Equals(obj.Name.TextValue, name, StringComparison.Ordinal));
    }

    private sealed class PartySnapshot
    {
        public ICharacter? Character { get; init; }
        public string SlotText { get; init; } = string.Empty;
        public string DisplayName { get; init; } = string.Empty;
        public string Job { get; init; } = string.Empty;
        public string HpText { get; init; } = string.Empty;
        public string DistanceText { get; init; } = string.Empty;
        public string RadarLabel { get; init; } = string.Empty;
    }
}
