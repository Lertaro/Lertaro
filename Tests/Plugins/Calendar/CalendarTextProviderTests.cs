using Lertaro.PluginSdk.Services;
using Lertaro.Plugins.Calendar.Data;

namespace Lertaro.Plugins.Calendar.Tests;

/// <summary>
/// Covers <see cref="CalendarTextProvider"/>, the one-line lunar-calendar reading the host's search-box clock shows.
/// </summary>
/// <remarks>
/// The provider reads the interface language through the same PluginSdk seam every other translated string
/// does, and its own switch through the plugin-settings seam, so these tests pin both (and restore them
/// afterwards) rather than depending on the machine's locale or on a real settings file.
/// </remarks>
[TestClass]
[DoNotParallelize]
public sealed class CalendarTextProviderTests
{
    private static readonly CalendarTextProvider Provider = new();
    private Func<string> _originalCultureFunc = null!;
    private Func<string, string, object?, object?>? _originalGetSettingFunc;

    [TestInitialize]
    public void SaveSeams()
    {
        _originalCultureFunc = TranslationService.CurrentCultureFunc;
        _originalGetSettingFunc = PluginSettingsService.GetSettingFunc;
        // A clean slate, so every test starts from "nothing has ever been persisted" (the switch's default)
        // rather than from whatever another test class happened to leave wired up.
        PluginSettingsService.GetSettingFunc = null;
    }

    [TestCleanup]
    public void RestoreSeams()
    {
        TranslationService.CurrentCultureFunc = _originalCultureFunc;
        TranslationService.NotifyCultureChanged(_originalCultureFunc());
        PluginSettingsService.GetSettingFunc = _originalGetSettingFunc;
    }

    private static void UseChinese() => TranslationService.CurrentCultureFunc = () => "zh-CN";

    /// <summary>Answers the plugin's own clock switch with <paramref name="enabled"/>, everything else default.</summary>
    private static void UseClockSwitch(bool enabled) =>
        PluginSettingsService.GetSettingFunc = (_, key, fallback) =>
            key == CalendarPlugin.LunarInClockKey ? enabled : fallback;

    [TestMethod]
    [DataRow(2026, 10, 4, "八月廿四")]
    [DataRow(2026, 10, 1, "八月廿一")]
    [DataRow(2026, 9, 7, "七月白露")]
    [DataRow(2026, 9, 23, "八月秋分")]
    [DataRow(2026, 9, 25, "八月中秋节")]
    [DataRow(2026, 9, 11, "八月初一")]
    [DataRow(2026, 2, 17, "正月春节")]
    // Leap months. 2023 ran a 闰二月 from 2023-03-22 to 2023-04-19, 2020 a 闰四月 from 05-23, and 2025 a
    // 闰六月 from 07-25; the whole point of the 闰 prefix is that a date in one of them must not read as the
    // month it repeats, so these are the cases where losing it would go unnoticed.
    [DataRow(2023, 3, 22, "闰二月初一")]
    [DataRow(2023, 4, 14, "闰二月廿四")]
    [DataRow(2023, 4, 19, "闰二月廿九")]
    [DataRow(2023, 4, 5, "闰二月清明")]
    [DataRow(2020, 5, 23, "闰四月初一")]
    [DataRow(2025, 7, 25, "闰六月初一")]
    [DataRow(2025, 8, 22, "闰六月廿九")]
    public void GetCalendarText_ReadsMonthThenDayTermOrFestival(int year, int month, int day, string expected)
    {
        UseChinese();

        Assert.AreEqual(expected, Provider.GetCalendarText(new DateTime(year, month, day)));
    }

    [TestMethod]
    public void GetCalendarText_ShowsNothingForALanguageWithoutAChineseCalendarLayer()
    {
        // Lunar dates, solar terms, and festival names are Chinese strings with no translation behind them, so the
        // other interface languages get an empty answer and the host leaves its clock line alone.
        TranslationService.CurrentCultureFunc = () => "en-US";

        Assert.AreEqual(string.Empty, Provider.GetCalendarText(new DateTime(2026, 9, 25)));
    }

    [TestMethod]
    public void GetCalendarText_ShowsNothingWhileThePluginsOwnSwitchIsOff()
    {
        // The switch lives in this plugin's settings, not the host's, so this is the whole of what a user
        // turning the clock's lunar-calendar text off has to produce.
        UseChinese();
        UseClockSwitch(enabled: false);

        Assert.AreEqual(string.Empty, Provider.GetCalendarText(new DateTime(2026, 9, 25)));
    }

    [TestMethod]
    public void GetCalendarText_IsOnWhenNothingHasEverBeenPersisted()
    {
        // The default is on, and a never-configured plugin has no stored value: the provider has to read the
        // same default its schema declares, or the line would be blank until someone visited the settings page.
        UseChinese();
        PluginSettingsService.GetSettingFunc = null;

        Assert.AreEqual("八月中秋节", Provider.GetCalendarText(new DateTime(2026, 9, 25)));
    }

    [TestMethod]
    public void GetCalendarText_ConvertsToTheRegionsScript()
    {
        // 中秋节/春节 come out of the library's Simplified tables and zh-HK writes them the other way, which
        // is the same conversion the month grid's own sublabels go through.
        TranslationService.CurrentCultureFunc = () => "zh-HK";
        var hongKong = Provider.GetCalendarText(new DateTime(2026, 9, 25));

        TranslationService.CurrentCultureFunc = () => "zh-CN";
        var mainland = Provider.GetCalendarText(new DateTime(2026, 9, 25));

        Assert.AreEqual("八月中秋節", hongKong);
        Assert.AreNotEqual(mainland, hongKong);
    }

    [TestMethod]
    public void LunarMonthText_NamesTheMonthRegardlessOfTheDay()
    {
        Assert.AreEqual("八月", ChineseCalendar.LunarMonthText(new DateTime(2026, 9, 11)));
        Assert.AreEqual("八月", ChineseCalendar.LunarMonthText(new DateTime(2026, 9, 25)));
        Assert.AreEqual("正月", ChineseCalendar.LunarMonthText(new DateTime(2026, 2, 17)));
        // A leap month is a month of its own as far as the reader is concerned, and the library already
        // carries the 闰 marker in MonthInChinese: the only way to lose it is to build the name by hand.
        Assert.AreEqual("闰二月", ChineseCalendar.LunarMonthText(new DateTime(2023, 3, 22)));
        Assert.AreEqual("闰四月", ChineseCalendar.LunarMonthText(new DateTime(2020, 5, 23)));
        Assert.AreEqual("闰六月", ChineseCalendar.LunarMonthText(new DateTime(2025, 7, 25)));
    }

    [TestMethod]
    public void GetCalendarText_KeepsALeapMonthApartFromTheOneItRepeats()
    {
        // 2023's 闰二月 follows its 二月, so the two months hold dates with the same day names. Without the 闰
        // the pair below would be the same string printed twice, and a reminder or a glance at the clock line
        // could not tell which of the two months it was in.
        UseChinese();
        var secondMonth = Provider.GetCalendarText(new DateTime(2023, 3, 14));
        var leapSecondMonth = Provider.GetCalendarText(new DateTime(2023, 4, 14));

        Assert.AreEqual("二月廿三", secondMonth);
        Assert.AreEqual("闰二月廿四", leapSecondMonth);
        Assert.AreNotEqual(secondMonth, leapSecondMonth);
    }
}
