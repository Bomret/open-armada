using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;

namespace OpenArmada.Tests;

[TestClass]
public class PlaySourcesTests
{
    static readonly Vector2 RealKeys = new(1, -1);

    [TestMethod]
    public void InAPlayRunARealHeldArrowKeyOrJoypadAxisGivesNoScroll() =>
        PlaySources.CameraKeys(true, _ => false, RealKeys).Should().Be(Vector2.Zero);

    [TestMethod]
    [DataRow("Left", -1f, 0f)]
    [DataRow("Right", 1f, 0f)]
    [DataRow("Up", 0f, 1f)]
    [DataRow("Down", 0f, -1f)]
    public void InAPlayRunTheRunsHeldArrowKeyScrolls(string key, float x, float y) =>
        PlaySources.CameraKeys(true, held => held == key, Vector2.Zero).Should().Be(new Vector2(x, y));

    [TestMethod]
    public void InAPlayRunOpposingHeldKeysCancel() =>
        PlaySources
            .CameraKeys(true, held => held is "Left" or "Right" or "Up" or "Down", RealKeys)
            .Should()
            .Be(Vector2.Zero);

    [TestMethod]
    public void OutsideAPlayRunTheCameraReadsRealInput() =>
        PlaySources.CameraKeys(false, _ => true, RealKeys).Should().Be(RealKeys);

    [TestMethod]
    public void InAPlayRunTheTransportHoversThePlayPointer() =>
        PlaySources.TransportHover(true, new Vector2(3, 4), new Vector2(100, 200)).Should().Be(new Vector2(3, 4));

    [TestMethod]
    public void InAPlayRunWithoutAPlayPointerTheTransportHoversNothing() =>
        PlaySources.TransportHover(true, null, new Vector2(100, 200)).Should().BeNull();

    [TestMethod]
    public void OutsideAPlayRunTheTransportHoversTheRealMouse() =>
        PlaySources.TransportHover(false, null, new Vector2(100, 200)).Should().Be(new Vector2(100, 200));
}
