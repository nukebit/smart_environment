using SmartEnvironment.Api.Sensors;
using SmartEnvironment.Api.Warnings;

namespace SmartEnvironment.Api.Tests.Unit;

public class WarningEvaluatorTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);

    // Onder- en bovengrens zelf zijn toegestaan; pas daarbuiten volgt een melding.
    [Theory]
    [InlineData("temperature", 19, null)]
    [InlineData("temperature", 21, null)]
    [InlineData("temperature", 23.5, null)]
    [InlineData("temperature", 18.99, "low")]
    [InlineData("temperature", 23.51, "high")]
    [InlineData("humidity", 40, null)]
    [InlineData("humidity", 55, null)]
    [InlineData("humidity", 70, null)]
    [InlineData("humidity", 39.99, "low")]
    [InlineData("humidity", 70.01, "high")]
    [InlineData("pressure", 1008, null)]
    [InlineData("pressure", 1018, null)]
    [InlineData("pressure", 1028, null)]
    [InlineData("pressure", 1007.99, "low")]
    [InlineData("pressure", 1028.01, "high")]
    public void Evaluate_ValueAroundLimits_ReturnsExpectedWarning(string metric, double value, string? direction)
    {
        var measurement = Measurement();
        SetValue(measurement, metric, value);

        var warnings = WarningEvaluator.Evaluate(measurement, Limits(), Now);

        if (direction is null) { Assert.Empty(warnings); return; }
        var warning = Assert.Single(warnings);
        var limit = Limits().Single(l => l.Id == metric);
        Assert.Equal(metric + "-" + direction, warning.Kind);
        Assert.Equal(value, warning.Value);
        Assert.Equal(direction == "high" ? limit.Maximum : limit.Minimum, warning.Limit);
        Assert.Equal(metric switch { "temperature" => "°C", "humidity" => "%", _ => "hPa" }, warning.Unit);
        Assert.Contains(direction == "high" ? "te hoog" : "te laag", warning.Title);
        Assert.False(string.IsNullOrWhiteSpace(warning.Advice));
        Assert.False(warning.Immediate);
    }

    [Theory]
    [InlineData("temperature", null)]
    [InlineData("temperature", double.NaN)]
    [InlineData("humidity", 100.01)]
    [InlineData("pressure", 0.0)]
    public void Evaluate_InvalidValue_ReturnsImmediateSensorWarning(string metric, double? value)
    {
        var measurement = Measurement();
        SetValue(measurement, metric, value);

        var warning = Assert.Single(WarningEvaluator.Evaluate(measurement, Limits(), Now));

        Assert.Equal(metric + "-invalid", warning.Kind);
        Assert.True(warning.Immediate);
        Assert.Null(warning.Limit);
        Assert.Equal(value is double v && double.IsFinite(v) ? value : null, warning.Value);
    }

    [Theory]
    [InlineData(-300, null)]
    [InlineData(-301, "stale")]
    [InlineData(60, null)]
    [InlineData(61, "invalid-time")]
    public void Evaluate_TimeAroundBoundary_ReturnsExpectedWarning(int seconds, string? kind)
    {
        var measurement = Measurement();
        measurement.Timestamp = Now.AddSeconds(seconds);

        var warnings = WarningEvaluator.Evaluate(measurement, Limits(), Now);

        if (kind is null) { Assert.Empty(warnings); return; }
        var warning = Assert.Single(warnings);
        Assert.Equal(kind, warning.Kind);
        Assert.True(warning.Immediate);
    }

    [Fact]
    public void Evaluate_MissingTimestamp_ReturnsOnlyInvalidTimeWarning()
    {
        var measurement = Measurement();
        measurement.Timestamp = default;
        measurement.Temperature = 30;

        var warning = Assert.Single(WarningEvaluator.Evaluate(measurement, Limits(), Now));

        Assert.Equal("invalid-time", warning.Kind);
        Assert.True(warning.Immediate);
    }

    [Fact]
    public void Evaluate_MultipleExceedances_ReturnsSeparateWarnings()
    {
        var measurement = Measurement();
        measurement.Temperature = 30;
        measurement.Humidity = 30;
        measurement.Pressure = 1040;

        var warnings = WarningEvaluator.Evaluate(measurement, Limits(), Now);

        Assert.Equal(new[] { "temperature-high", "humidity-low", "pressure-high" }, warnings.Select(w => w.Kind));
    }

    private static UrbanSenseMeasurement Measurement() => new()
    {
        Timestamp = Now, Temperature = 21, Humidity = 55, Pressure = 1018
    };

    private static MeasurementLimit[] Limits() =>
    [
        new() { Id = "temperature", Minimum = 19, Maximum = 23.5 },
        new() { Id = "humidity", Minimum = 40, Maximum = 70 },
        new() { Id = "pressure", Minimum = 1008, Maximum = 1028 }
    ];

    private static void SetValue(UrbanSenseMeasurement measurement, string metric, double? value)
    {
        switch (metric)
        {
            case "temperature": measurement.Temperature = value; break;
            case "humidity": measurement.Humidity = value; break;
            case "pressure": measurement.Pressure = value; break;
        }
    }
}
