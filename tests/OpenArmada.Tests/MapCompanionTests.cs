using System.IO;
using System.Linq;
using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;

namespace OpenArmada.Tests;

[TestClass]
public class MapCompanionTests
{
    [TestMethod]
    public void MdfHoldsOneStartCellPerLocation()
    {
        var starts = Mdf.Read("StartLocations = 2\r\nStart1 = 53 61\r\nStart2 = 63 61\r\n");
        starts
            .ToArray()
            .Should()
            .Equal(
                new[]
                {
                    new StartCell { X = 53, Y = 61 },
                    new StartCell { X = 63, Y = 61 },
                }
            );
    }

    [TestMethod]
    public void MdfWithFewerStartsThanItsCountFails()
    {
        var e = FluentActions
            .Invoking(() => Mdf.Read("StartLocations = 3\r\nStart1 = 1 1\r\nStart2 = 2 2\r\n"))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("Start3");
    }

    [TestMethod]
    public void MdfCountOutsideTwoToEightFails()
    {
        FluentActions.Invoking(() => Mdf.Read("StartLocations = 9\r\n")).Should().ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void MdfCellOutsideTheGridFails()
    {
        FluentActions
            .Invoking(() => Mdf.Read("StartLocations = 2\r\nStart1 = 118 1\r\nStart2 = 1 1\r\n"))
            .Should()
            .ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void MdfLineItDoesNotKnowIsReported()
    {
        var e = FluentActions
            .Invoking(() => Mdf.Read("StartLocations = 2\r\nStart1 = 1 1\r\nStart2 = 1 1\r\nFoo = 1\r\n"))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("Foo");
    }

    [TestMethod]
    public void MdfStartGivenTwiceIsReported()
    {
        var e = FluentActions
            .Invoking(() => Mdf.Read("StartLocations = 2\r\nStart1 = 1 1\r\nStart1 = 2 2\r\nStart2 = 1 1\r\n"))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("Start1");
    }

    [TestMethod]
    [DataRow("StartLocations = 1\r\nStart1 = 1 1\r\n")]
    [DataRow("StartLocations = many\r\nStart1 = 1 1\r\nStart2 = 2 2\r\n")]
    [DataRow("Start1 = 1 1\r\nStart2 = 2 2\r\n")]
    [DataRow("")]
    public void MdfWithAnUnusableOrMissingStartLocationsIsRejected(string text)
    {
        var e = FluentActions.Invoking(() => Mdf.Read(text)).Should().ThrowExactly<InvalidDataException>().Which;
        e.Message.Should().Be("mdf StartLocations is missing or outside 2..8");
    }

    [TestMethod]
    [DataRow("-1 1", "-1 1")]
    [DataRow("1 -1", "1 -1")]
    [DataRow("1 2 3", "1 2 3")]
    public void MdfStartThatIsNotTwoCellsIsRejectedNamingTheStart(string cells, string shown)
    {
        var e = FluentActions
            .Invoking(() => Mdf.Read($"StartLocations = 2\r\nStart1 = {cells}\r\nStart2 = 1 1\r\n"))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Be($"mdf Start1 is not two cells of 0..117: '{shown}'");
    }

    [TestMethod]
    public void MdfLineWithNoEqualsSignIsRejectedNamingTheLine()
    {
        var e = FluentActions
            .Invoking(() => Mdf.Read("StartLocations 2\r\n"))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Be("mdf line 'StartLocations 2' is not 'name = values'");
    }

    [TestMethod]
    [DataRow("-1\r\n")]
    [DataRow("")]
    public void PthWithANegativeCountOrNoTextDoesNotHoldACount(string text)
    {
        var e = FluentActions.Invoking(() => Pth.Read(text)).Should().ThrowExactly<InvalidDataException>().Which;
        e.Message.Should().StartWith("pth does not hold a count and exactly that many points of three numbers");
    }

    [TestMethod]
    [DataRow("NaN")]
    [DataRow("Infinity")]
    [DataRow("-Infinity")]
    public void PthValueThatIsNotFiniteIsRejectedNamingTheValue(string value)
    {
        var e = FluentActions
            .Invoking(() => Pth.Read($"1\r\n0 {value} 0\r\n"))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Be($"pth value '{value}' is not a finite number");
    }

    [TestMethod]
    public void PthHoldsItsPoints()
    {
        var points = Pth.Read("2\r\n0 0 -60.0\r\n-50 0 0\r\n");
        points.ToArray().Should().Equal(new[] { new Vector3(0, 0, -60), new Vector3(-50, 0, 0) });
    }

    [TestMethod]
    public void PthWithFewerPointsThanItsCountFails()
    {
        FluentActions.Invoking(() => Pth.Read("3\r\n0 0 1\r\n")).Should().ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void PthWithTrailingValuesFails()
    {
        FluentActions.Invoking(() => Pth.Read("1\r\n0 0 1\r\n5\r\n")).Should().ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void PthCountBeyondTheFileFailsWithoutAllocating()
    {
        FluentActions.Invoking(() => Pth.Read("2000000000\r\n0 0 1\r\n")).Should().ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void StartCellsMapToTheGroundWithNorthUp()
    {
        var b = new MapBounds
        {
            MinX = 0,
            MaxX = 6400,
            MinY = -28.5f,
            MaxY = 105.5f,
            MinZ = 0,
            MaxZ = 3200,
        };
        b.FromStartCell(new StartCell { X = 0, Y = 0 }).Should().Be((0f, 3200f));
        b.FromStartCell(new StartCell { X = 117, Y = 117 }).Should().Be((6400f, 0f));
    }

    [TestMethod]
    public void ImageMappingPutsPlusXRightAndMaxZAtTheTopOfTheLetterbox()
    {
        var b = new MapBounds
        {
            MinX = 0,
            MaxX = 6400,
            MinY = 0,
            MaxY = 1,
            MinZ = 0,
            MaxZ = 3200,
        }; // twice as wide as deep: rows 32..96 of 128
        b.ToImage(0, 0, 128).Should().Be((0f, 96f));
        b.ToImage(6400, 3200, 128).Should().Be((128f, 32f));
    }
}
