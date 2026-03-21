namespace Throwaway.Core.Annotations;

[AttributeUsage(AttributeTargets.Field)]
public class ErrorTemplateAttribute(string template) : Attribute
{
    public string Template { get; } = template;
}