using System.Collections.Generic;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace Aralik.EditorTools
{
    /// <summary>The cheapest preset has neither shadows nor ambient occlusion, their combinations are never needed.</summary>
    sealed class ShaderStripper : IPreprocessShaders
    {
        public int callbackOrder => 20;

        static readonly ShaderKeyword Low = new ShaderKeyword("_ARALIK_LOW");
        static readonly ShaderKeyword Shadows = new ShaderKeyword("_ADDITIONAL_LIGHT_SHADOWS");
        static readonly ShaderKeyword Occlusion = new ShaderKeyword("_SCREEN_SPACE_OCCLUSION");

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
        {
            if (!shader.name.Contains("Aralik"))
            {
                return;
            }
            for (int i = data.Count - 1; i >= 0; i--)
            {
                ShaderKeywordSet set = data[i].shaderKeywordSet;
                if (set.IsEnabled(Low) && (set.IsEnabled(Shadows) || set.IsEnabled(Occlusion)))
                {
                    data.RemoveAt(i);
                }
            }
        }
    }
}
