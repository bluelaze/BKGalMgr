using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using BKGalMgr.Extensions;
using BKGalMgr.Helpers;
using BKGalMgr.Services;
using BKGalMgr.ViewModels;
using BKGalMgr.ViewModels.Pages;
using CommunityToolkit.WinUI.Controls;
using Mapster;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Windows.Devices.Lights;
using Windows.Foundation;
using Windows.Foundation.Collections;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace BKGalMgr.Views.Pages;

/// <summary>
/// An empty page that can be used on its own or navigated to within a Frame.
/// </summary>
public sealed partial class GamePlayPage : Page
{
    public GamePlayPageViewModel ViewModel { get; }

    public GamePlayPage()
    {
        ViewModel = App.GetRequiredService<GamePlayPageViewModel>();
        DataContext = this;
        this.InitializeComponent();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel.Game = e.Parameter as GameInfo;
        _ = LoadTheme();
    }

    private async Task LoadTheme()
    {
        var theme = ViewModel.Game.CustomTheme;
        if (theme.ThemeType == CustomThemeType.Default)
        {
            if (ViewModel.Game.Cover.IsNullOrEmpty() || !File.Exists(ViewModel.Game.Cover))
                return;

            // 每次都重新计算主色调
            var colors = await Task.Run(() =>
            {
                var startColor = ColorHelper.GetImagePrimaryColor(ViewModel.Game.Cover, true);
                var endColor = ColorHelper.GenerateLighterOrDarkerColor(startColor, false, 0.3f);

                return (startColor.ToString(), endColor.ToString());
            });
            theme.LinearGradientStartColor = colors.Item1;
            theme.LinearGradientEndColor = colors.Item2;

            theme.RequestedTheme = ElementTheme.Dark;
        }
    }

    private async Task StartGame(GameInfo gameInfo, string leGuid)
    {
        TargetInfo targetInfo = gameInfo.SelectedTarget;
        if (targetInfo == null)
        {
            App.MainWindow.SelecteTarget(gameInfo);
            return;
        }

        if (gameInfo.PlayStatus == PlayStatus.Playing)
        {
            gameInfo.PlayStatus = PlayStatus.Pause;
            targetInfo.PlayStatus = PlayStatus.Pause;
            return;
        }
        else if (gameInfo.PlayStatus == PlayStatus.Pause)
        {
            gameInfo.PlayStatus = PlayStatus.Playing;
            targetInfo.PlayStatus = PlayStatus.Playing;
            return;
        }

        if (!File.Exists(targetInfo.TargetExePath))
        {
            if (targetInfo.IsArchive && await DialogHelper.ShowConfirm(LanguageHelper.GetString("Msg_Target_Deachive")))
            {
                App.ShowLoading();
                await targetInfo.DeArchive();
                App.HideLoading();
            }
            if (!File.Exists(targetInfo.TargetExePath))
            {
                App.ShowErrorMessage(
                    LanguageHelper.GetString("Msg_TargetExe_Invalid").Format(targetInfo.TargetExePath)
                );
                return;
            }
        }

        Process gameProcess;
        bool startSuccess = false;

        // 以默认配置运行
        if (targetInfo.EnableLocalEmulator && leGuid.IsNullOrEmpty())
        {
            leGuid = LEProfileInfo.RunGuid;
        }

        if (leGuid.IsNullOrEmpty())
        {
            // normal start
            gameProcess = new();
            gameProcess.StartInfo.FileName = targetInfo.TargetExePath;
            gameProcess.StartInfo.UseShellExecute = true;
            gameProcess.StartInfo.WorkingDirectory = targetInfo.TargetPath;
            try
            {
                try
                {
                    startSuccess = gameProcess.Start();
                }
                catch
                {
                    startSuccess = false;
                }
                if (!startSuccess)
                {
                    // retry
                    gameProcess.StartInfo.UseShellExecute = false;
                    startSuccess = gameProcess.Start();
                }
            }
            catch
            {
                startSuccess = false;
            }
        }
        else if (
            ViewModel.Settings.LocalEmulator.LEProcPath.IsNullOrEmpty()
            || !File.Exists(ViewModel.Settings.LocalEmulator.LEProcPath)
        )
        {
            App.ShowErrorMessage(
                LanguageHelper
                    .GetString("Msg_LocalEmulator_Invalid")
                    .Format(ViewModel.Settings.LocalEmulator.LEProcPath)
            );
            return;
        }
        else if (leGuid == LEProfileInfo.RunGuid)
        {
            gameProcess = LocaleEmulatorHelper.RunDefault(
                ViewModel.Settings.LocalEmulator.LEProcPath,
                targetInfo.TargetExePath
            );
            startSuccess = gameProcess != null;
        }
        else if (leGuid == LEProfileInfo.ManageGuid)
        {
            gameProcess = LocaleEmulatorHelper.ManageApp(
                ViewModel.Settings.LocalEmulator.LEProcPath,
                targetInfo.TargetExePath
            );
            startSuccess = gameProcess != null;
        }
        else
        {
            gameProcess = LocaleEmulatorHelper.RunAs(
                ViewModel.Settings.LocalEmulator.LEProcPath,
                targetInfo.TargetExePath,
                leGuid
            );
            startSuccess = gameProcess != null;
        }

        if (!startSuccess)
        {
            App.ShowErrorMessage(LanguageHelper.GetString("Msg_TargetExe_Start_Fail").Format(targetInfo.TargetExePath));
            return;
        }
        _ = StartTiming(gameInfo, gameProcess);
    }

    record struct MainWindowProcess(Process value);

    private async Task StartTiming(GameInfo gameInfo, Process gameProcess)
    {
        // 尽快获取子进程列表
        var childProcesses = gameProcess.GetChildProcesses();
        var mainWindowProcess = new MainWindowProcess();

        TargetInfo targetInfo = gameInfo.SelectedTarget;
        targetInfo.LastPlayDate = DateTime.Now;
        targetInfo.SaveJsonFile();

        gameInfo.LastPlayDate = targetInfo.LastPlayDate;
        gameInfo.AddPlayedPeriodToFirst(new(gameInfo.LastPlayDate, DateTime.Now, TimeSpan.Zero));
        gameInfo.SaveJsonFile();

        var playedPeriod = gameInfo.PlayedPeriods.First();
        var savePlayedTime = () =>
        {
            if (gameInfo.StopTimingWhenNotActive)
            {
                if (mainWindowProcess.value?.Id == ProcessExtensions.GetForegroundWindowProcess()?.Id)
                {
                    gameInfo.PlayStatus = PlayStatus.Playing;
                    targetInfo.PlayStatus = PlayStatus.Playing;
                }
                else
                {
                    gameInfo.PlayStatus = PlayStatus.Pause;
                    targetInfo.PlayStatus = PlayStatus.Pause;
                }
            }

            if (gameInfo.PlayStatus == PlayStatus.Stop)
                return;

            var timeCost = TimeSpan.FromSeconds(1);

            playedPeriod.EndTime = DateTime.Now;

            if (gameInfo.PlayStatus == PlayStatus.Pause)
            {
                playedPeriod.PauseTime += timeCost;
                gameInfo.SaveJsonFile();
                return;
            }

            targetInfo.PlayedTime += timeCost;
            targetInfo.SaveJsonFile();

            gameInfo.PlayedTime += timeCost;
            gameInfo.SaveJsonFile();
        };

        // update game here, but need in open target?
        targetInfo.Game = gameInfo;

        gameInfo.PlayStatus = PlayStatus.Playing;
        targetInfo.PlayStatus = PlayStatus.Playing;

        var timer = Observable
            .Interval(TimeSpan.FromSeconds(1))
            .ObserveOn(SynchronizationContext.Current)
            .Subscribe(_ =>
            {
                savePlayedTime();
            });

        gameInfo.StartSavePathMonitoring();
        // 有可能用到LE或者启动器之类的，有可能是链式启动的，需要等待所有有窗口的进程结束
        gameInfo.PlayCancelTokenSource = new CancellationTokenSource();
        try
        {
            // 稍微等下，避免窗口未创建
            // 测试如果使用LE启动，有些游戏是容易断链的，找不到最后的游戏窗口进程
            await Task.Delay(1000);
            // 有可能中间还有子进程中转，但如果连续中转两次，那么延迟一秒可能就导致找不到
            if (gameProcess.IsMainWindowProcess())
            {
                mainWindowProcess.value = gameProcess;
            }
            else
            {
                if (!childProcesses.Any())
                    childProcesses = gameProcess.GetChildProcesses();

                foreach (var c in childProcesses)
                {
                    if (c.FindMainWindowProcess() is Process p)
                    {
                        mainWindowProcess.value = p;
                        break;
                    }
                }
                // 像是花钟1的汉化，会让汉化exe拉起游戏exe，
                // 游戏exe显示出窗口会等一会，导致识别不到
                if (childProcesses.Any() && mainWindowProcess.value == null)
                {
                    mainWindowProcess.value = childProcesses.First();
                }
            }
            // 如果没找到，就直接等待原始进程结束
            if (mainWindowProcess.value == null)
            {
                mainWindowProcess.value = gameProcess;
            }
            await mainWindowProcess.value.WaitForExitAsync(gameInfo.PlayCancelTokenSource.Token);

            // 针对链式启动的游戏
            if ((DateTime.Now - playedPeriod.BenginTime).TotalSeconds < 15)
            {
                var targetExeName = LocaleEmulatorHelper.GetShortcutTargetPath(targetInfo.TargetExePath);
                // LE可能会先拉起GUI
                var children = mainWindowProcess.value.GetChildProcesses();
                if (
                    children.FirstOrDefault() is Process p
                    && p.MainModule.ModuleName.Equals("LEGUI.exe", StringComparison.OrdinalIgnoreCase)
                )
                {
                    mainWindowProcess.value = p;
                    await mainWindowProcess.value.WaitForExitAsync(gameInfo.PlayCancelTokenSource.Token);
                    children = mainWindowProcess.value.GetChildProcesses();
                }

                if (
                    children?.FirstOrDefault(
                        (t) =>
                        {
                            return string.Equals(
                                Path.GetFullPath(t?.MainModule.FileName),
                                Path.GetFullPath(targetExeName),
                                StringComparison.OrdinalIgnoreCase
                            );
                        }
                    )
                    is Process p2
                )
                {
                    mainWindowProcess.value = p2;
                    await mainWindowProcess.value.WaitForExitAsync(gameInfo.PlayCancelTokenSource.Token);
                }
                else
                {
                    // 二次拉起游戏的情况
                    await Task.Delay(1500);
                    foreach (var process in ProcessExtensions.GetAllWindowProcess())
                    {
                        if (
                            string.Equals(
                                Path.GetFullPath(process?.MainModule.FileName),
                                Path.GetFullPath(targetExeName),
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                        {
                            mainWindowProcess.value = process;
                            await mainWindowProcess.value.WaitForExitAsync(gameInfo.PlayCancelTokenSource.Token);
                        }
                    }
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            App.ShowErrorMessage(LanguageHelper.GetString("Msg_WaitForAllExit_Exception").Format(ex.Message));
            try
            {
                await Task.Delay(TimeSpan.FromDays(1), gameInfo.PlayCancelTokenSource.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex2)
            {
                App.ShowErrorMessage(ex2.Message);
            }
        }

        gameInfo.PlayCancelTokenSource.Dispose();
        gameInfo.PlayCancelTokenSource = null;
        timer.Dispose();

        gameInfo.PlayStatus = PlayStatus.Stop;
        targetInfo.PlayStatus = PlayStatus.Stop;

        playedPeriod.EndTime = DateTime.Now;
        gameInfo.SaveJsonFile();

        // 存档备份
        if (gameInfo.StopSavePathMonitoring() is string savePath && !savePath.IsNullOrEmpty())
        {
            string saveFolderPath = Path.GetDirectoryName(savePath);

            ContentDialog dialog = DialogHelper.GetConfirmDialog();
            // 可重新选择存档文件
            TextBlock msgTextBlk = new TextBlock()
            {
                Text = LanguageHelper.GetString("Msg_SaveData_Path_Detected").Format(saveFolderPath),
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
            };
            Button pickFolder = new Button()
            {
                Style = (Style)App.Current.Resources["IconButtonStyle"],
                BorderBrush = null,
                Content = new FontIcon()
                {
                    Foreground = (SolidColorBrush)App.Current.Resources["SystemFillColorCautionBrush"],
                    Glyph = "\uE838",
                },
            };
            pickFolder.Click += async (object sender, RoutedEventArgs e) =>
            {
                if (await FileSystemMisc.PickSingleFileAsync([], saveFolderPath) is string saveFile)
                {
                    saveFolderPath = Path.GetDirectoryName(saveFile);
                    msgTextBlk.Text = LanguageHelper.GetString("Msg_SaveData_Path_Detected").Format(saveFolderPath);
                }
            };

            dialog.Title = pickFolder;
            dialog.Content = msgTextBlk;
            dialog.PrimaryButtonText = LanguageHelper.GetString("Msg_SaveData_Path_Save_And_AutoBackup");
            dialog.SecondaryButtonText = LanguageHelper.GetString("Msg_SaveData_Path_Save_Only");

            var ret = await dialog.ShowAsync();
            if (ret == ContentDialogResult.Primary)
            {
                gameInfo.SaveDataSettings.AutoBackup = true;
                gameInfo.SaveDataSettings.SaveDataFolderPath = saveFolderPath;
                gameInfo.SaveDataSettings.SaveJsonFile();
            }
            else if (ret == ContentDialogResult.Secondary)
            {
                gameInfo.SaveDataSettings.SaveDataFolderPath = saveFolderPath;
                gameInfo.SaveDataSettings.SaveJsonFile();
            }
        }
        if (gameInfo.SaveDataSettings.AutoBackup)
        {
            var savedata = gameInfo.NewSaveData();
            savedata.Name = LanguageHelper.GetString("SaveDataInfo_Auto_Backup");
            if (await gameInfo.AddSaveData(savedata) == false)
            {
                App.ShowErrorMessage(LanguageHelper.GetString("Msg_SaveData_Auto_Backup_Fail"));
            }
        }
    }

    private void SegmentedItem_Loaded(object sender, RoutedEventArgs e)
    {
        var segmentedItem = sender as SegmentedItem;
        if (segmentedItem.FindDescendant("PART_Hover") is Border ele)
        {
            ele.CornerRadius = new(12);
        }
    }

    private void back_Button_Click(object sender, RoutedEventArgs e)
    {
        App.MainWindow.NavigateToMainPage();
    }

    private async void play_Button_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Game.PlayStatus != PlayStatus.Stop && ViewModel.Game.StopTimingWhenNotActive)
        {
            App.ShowWarningMessage(LanguageHelper.GetString("Msg_Toggle_Off_Auto_Stop_Timing"));
            ViewModel.Game.StopTimingWhenNotActive = false;
        }
        await StartGame(ViewModel.Game, "");
    }

    private void stop_Button_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.Game.PlayCancelTokenSource?.Cancel();
    }

    private void local_emulator_MenuFlyout_Opening(object sender, object e)
    {
        var menu = sender as MenuFlyout;
        menu.Items.Clear();
        foreach (var profile in ViewModel.Settings.LocalEmulator.Profiles)
        {
            if (!profile.IsSeparator)
            {
                var item = new MenuFlyoutItem() { Text = profile.Name, Tag = profile.Guid };

                if (profile.Guid == LEProfileInfo.RunGuid)
                    item.Icon = new ImageIcon() { Source = (ImageSource)App.Current.Resources["LocalEmulatorYellow"] };
                else if (profile.Guid == LEProfileInfo.ManageGuid)
                    item.Icon = new ImageIcon() { Source = (ImageSource)App.Current.Resources["LocalEmulatorGray"] };
                else
                    item.Icon = new ImageIcon() { Source = (ImageSource)App.Current.Resources["LocalEmulatorPurple"] };

                item.Click += local_emulator_MenuFlyoutItem_Click;
                menu.Items.Add(item);
            }
            else
            {
                menu.Items.Add(new MenuFlyoutSeparator());
            }
        }
    }

    private async void local_emulator_MenuFlyoutItem_Click(object sender, RoutedEventArgs e)
    {
        var menuItem = sender as MenuFlyoutItem;
        await StartGame(ViewModel.Game, menuItem.Tag as string);
    }

    private void cover_Image_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        ViewModel.Game.LoadCover();
        if (ViewModel.Game.Covers.Count > 0)
            App.ShowImages(ViewModel.Game, ViewModel.Game.Covers, 0);
    }

    private void gallery_Button_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.Game.LoadGallery();
        if (ViewModel.Game.Gallery.Count > 0)
            App.ShowImages(ViewModel.Game, ViewModel.Game.Gallery, 0);
    }

    private void special_Button_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.Game.LoadSpecial();
        if (ViewModel.Game.Special.Count > 0)
            App.ShowImages(ViewModel.Game, ViewModel.Game.Special, 0);
    }

    private void screenshot_Button_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.Game.LoadScreenshot();
        if (ViewModel.Game.Screenshot.Count > 0)
            App.ShowImages(ViewModel.Game, ViewModel.Game.Screenshot, 0);
    }

    private async void screen_capture_Button_Click(object sender, RoutedEventArgs e)
    {
        var targetInfo = ViewModel.Game.SelectedTarget;
        App.MainWindow.Hide();

        await Task.Delay(225);
        targetInfo.DoScreenCapture();

        App.MainWindow.Show();
    }

    private void library_Button_Click(object sender, RoutedEventArgs e)
    {
        MainPage.NavigateTo(typeof(LibraryAndManagePage), ViewModel.Game);
        App.MainWindow.NavigateToMainPage();
    }

    private void character_FlipView_Loaded(object sender, RoutedEventArgs e)
    {
        var preButton = character_FlipView.FindDescendant("PreviousButtonHorizontal");
        var nextButton = character_FlipView.FindDescendant("NextButtonHorizontal");
        if (preButton is Button pre)
            pre.Opacity = 0;
        if (nextButton is Button next)
            next.Opacity = 0;
    }

    private void character_illustration_Image_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        var images = ViewModel.Game.Characters.Select(c => c.Illustration).ToList();
        App.ShowImages(ViewModel.Game, images, character_FlipView.SelectedIndex);
    }

    private void targets_Button_Click(object sender, RoutedEventArgs e)
    {
        App.MainWindow.SelecteTarget(ViewModel.Game);
    }

    private void bangumi_MenuFlyoutItem_Click(object sender, RoutedEventArgs e)
    {
        BangumiService.OpenSubjectPage(ViewModel.Game.BangumiSubjectId);
    }

    private void t2dfan_MenuFlyoutItem_Click(object sender, RoutedEventArgs e)
    {
        T2DFanService.OpenSubjectPage(ViewModel.Game.T2DFanSubjectId);
    }

    private ThemeInfo _themeOldValue;

    private void custom_theme_MenuFlyoutItem_Click(object sender, RoutedEventArgs e)
    {
        _themeOldValue = new();
        ViewModel.Game.CustomTheme.Adapt(_themeOldValue);
        custom_theme_popup_Grid.Visibility = Visibility.Visible;
    }

    private void custom_theme_confirm_Button_Click(object sender, RoutedEventArgs e)
    {
        custom_theme_popup_Grid.Visibility = Visibility.Collapsed;
        // 选择Default后，原本的色调不会加载，点击确定后才会重新计算，
        // 实现上是可以事件通知类型变更的，但是切换上要处理的太多，先这样吧
        _ = LoadTheme();
        ViewModel.Game.SaveJsonFile();
    }

    private void custom_theme_cancel_Button_Click(object sender, RoutedEventArgs e)
    {
        _themeOldValue.Adapt(ViewModel.Game.CustomTheme);
        custom_theme_popup_Grid.Visibility = Visibility.Collapsed;
        _ = LoadTheme();
    }

    private void select_game_process_MenuFlyoutItem_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Game.SelectedTarget == null)
        {
            App.MainWindow.SelecteTarget(ViewModel.Game);
            return;
        }
        select_game_process_ListView.ItemsSource = ProcessExtensions.GetAllWindowProcess();
        select_game_process_Grid.Visibility = Visibility.Visible;
    }

    private void select_game_process_confirm_Button_Click(object sender, RoutedEventArgs e)
    {
        if (select_game_process_ListView.SelectedItem is Process gameProcess)
            _ = StartTiming(ViewModel.Game, gameProcess);
        select_game_process_Grid.Visibility = Visibility.Collapsed;
    }

    private void select_game_process_cancel_Button_Click(object sender, RoutedEventArgs e)
    {
        select_game_process_Grid.Visibility = Visibility.Collapsed;
    }

    private void toggle_stop_timing_MenuFlyoutItem_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.Game.StopTimingWhenNotActive = !ViewModel.Game.StopTimingWhenNotActive;
        if (!ViewModel.Game.StopTimingWhenNotActive && ViewModel.Game.PlayStatus != PlayStatus.Stop)
        {
            ViewModel.Game.PlayStatus = PlayStatus.Playing;
            ViewModel.Game.SelectedTarget.PlayStatus = PlayStatus.Playing;
        }
    }

    private void only_start_game_MenuFlyoutItem_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Game.SelectedTarget == null)
        {
            App.MainWindow.SelecteTarget(ViewModel.Game);
            return;
        }
        Process.Start(LocaleEmulatorHelper.GetShortcutTargetPath(ViewModel.Game.SelectedTarget.TargetExePath));
    }

    private void disable_system_scale_MenuFlyoutItem_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.Game.DisableSystemScale(ViewModel.Game.SelectedTarget.DpiOverride == Enums.DpiOverrideMode.None);
    }
}
