using System.ComponentModel.DataAnnotations;

namespace Machly.Web.ViewModels
{
    public class ConditionalRangeAttribute : ValidationAttribute
    {
        private readonly double _minimum;
        private readonly double _maximum;

        public ConditionalRangeAttribute(double minimum, double maximum)
        {
            _minimum = minimum;
            _maximum = maximum;
        }

        protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
        {
            if (value == null)
            {
                return ValidationResult.Success; // Permitir null o 0
            }

            if (value is double doubleValue)
            {
                // Si el valor es 0, no validar (permitir valor por defecto)
                if (doubleValue == 0)
                {
                    return ValidationResult.Success;
                }

                // Si el valor no es 0, validar el rango
                if (doubleValue < _minimum || doubleValue > _maximum)
                {
                    return new ValidationResult(ErrorMessage ?? $"El valor debe estar entre {_minimum} y {_maximum}.");
                }
            }

            return ValidationResult.Success;
        }
    }
}

