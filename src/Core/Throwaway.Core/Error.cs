using System.Reflection;
using Throwaway.Core.Annotations;

namespace Throwaway.Core;

public sealed record Error(string Message, Enum Code)
{
    private static string GetTemplate(Enum code) => code.GetType()
        .GetField(code.ToString())!
        .GetCustomAttribute<ErrorTemplateAttribute>()!
        .Template;

    public static Error Create<TEnum>(TEnum code, params object[] args) where TEnum : Enum => new(
        args.Length > 0 ? FormatTemplate(GetTemplate(code), args) : GetTemplate(code),
        code);

    private static string FormatTemplate(string template, object[] args)
    {
        try
        {
            return string.Format(template, args);
        }
        catch (FormatException)
        {
            // If formatting fails due to missing arguments, return template with available substitutions
            // This handles cases where fewer arguments are provided than placeholders in template
            return TryPartialFormat(template, args);
        }
    }

    private static string TryPartialFormat(string template, object[] args)
    {
        var result = template;
        for (var i = 0; i < args.Length; i++)
        {
            var placeholder = $"{{{i}}}";
            if (result.Contains(placeholder)) result = result.Replace(placeholder, args[i].ToString());
        }

        return result;
    }

    public static implicit operator Error(string message) => new(message, null!);

    public static implicit operator Error(Exception ex) => new(ex.Message, null!);

    public static implicit operator Error((Enum code, object[] args) error) => Create(error.code, error.args);

    public static implicit operator Error(Enum code) => Create(code);
}