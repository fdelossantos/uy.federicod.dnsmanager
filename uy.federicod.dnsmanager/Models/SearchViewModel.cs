using Microsoft.AspNetCore.Mvc.ModelBinding;
using System.ComponentModel.DataAnnotations;
using uy.federicod.dnsmanager.logic.Models;

namespace uy.federicod.dnsmanager.Models;

public sealed class SearchViewModel
{
    public const string LabelPattern = @"^(?!-)[A-Za-z0-9-]{1,63}(?<!-)$";
    public const string LabelError = "Usá entre 1 y 63 letras sin tilde, números o guiones internos, sin puntos ni espacios.";

    private string domain = "";

    [Required(ErrorMessage = "Ingresá un nombre para buscar.")]
    [RegularExpression(LabelPattern, ErrorMessage = LabelError)]
    public string Domain
    {
        get => domain;
        set => domain = (value ?? "").Trim().ToLowerInvariant();
    }

    [BindNever]
    public string[] Zones { get; set; } = [];

    [BindNever]
    public SearchModel[]? Results { get; set; }
}
