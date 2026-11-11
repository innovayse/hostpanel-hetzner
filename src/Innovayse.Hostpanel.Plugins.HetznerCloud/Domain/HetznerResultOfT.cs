using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>How Hetzner Cloud answered a call that returns a value: the value, or a clear, final refusal.</summary>
/// <typeparam name="T">The kind of value a successful answer carries.</typeparam>
public sealed class HetznerResult<T>
    where T : class
{
    /// <summary>The value of a successful answer, or <see langword="null"/> for a refusal.</summary>
    private readonly T? _value;

    /// <summary>Initializes the result.</summary>
    /// <param name="value">The value, or <see langword="null"/> for a refusal.</param>
    /// <param name="failure">The failure, or <see langword="null"/> for a successful answer.</param>
    private HetznerResult(T? value, HetznerFailure? failure)
    {
        _value = value;
        Failure = failure;
    }

    /// <summary>Gets why the platform refused, or <see langword="null"/> when it answered with a value.</summary>
    public HetznerFailure? Failure { get; }

    /// <summary>Gets the value of a successful answer.</summary>
    /// <exception cref="InvalidOperationException">The answer is a refusal and has no value.</exception>
    public T Value => _value ?? throw new InvalidOperationException("A refused answer has no value.");

    /// <summary>Builds the answer for a value the platform gave.</summary>
    /// <param name="value">The value.</param>
    /// <returns>A successful result.</returns>
    public static HetznerResult<T> Accept(T value)
    {
        return new HetznerResult<T>(value, null);
    }

    /// <summary>Builds the answer for a refusal.</summary>
    /// <param name="failure">Why the platform refused.</param>
    /// <returns>A refused result.</returns>
    public static HetznerResult<T> Fail(HetznerFailure failure)
    {
        return new HetznerResult<T>(null, failure);
    }
}
