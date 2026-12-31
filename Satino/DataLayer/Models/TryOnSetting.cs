using System;
using System.ComponentModel.DataAnnotations;

namespace Satino.Models
{
    public class TryOnSetting
    {
        [Key]
        public int Id { get; set; }

        public bool Enabled { get; set; } = true;

        /// <summary>
        /// Marks which provider tab is currently active on the storefront.
        /// </summary>
        public bool IsActiveProvider { get; set; } = false;

        /// <summary>
        /// "Gemini", "OpenAI", or "Custom"
        /// </summary>
        [MaxLength(40)]
        public string Provider { get; set; } = "Gemini";

        [MaxLength(500)]
        public string ApiKey { get; set; } = "";

        [MaxLength(160)]
        public string Model { get; set; } = "";

        [MaxLength(500)]
        public string CustomEndpoint { get; set; } = "";

        [MaxLength(1500)]
        public string PromptTemplate { get; set; } =
            "Create a realistic studio fashion photograph showing the exact person from the first image wearing the scarf/shawl/product from the second image ({productName}{colorPart}). Preserve the person's face, expression, skin tone, and lighting naturally. Wrap the fabric realistically around the head and shoulders. Do not add text, logos, or watermarks.";

        public DateTime UpdatedAt { get; set; } = DateTime.Now;
    }
}
