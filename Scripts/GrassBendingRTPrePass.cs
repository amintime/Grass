using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GrassSystem
{
    public class GrassBendingRTPrePass : ScriptableRendererFeature
    {
        class CustomRenderPass : ScriptableRenderPass
        {
            static readonly int _GrassBendingRT_pid = Shader.PropertyToID("_GrassBendingRT");
            static readonly RenderTargetIdentifier _GrassBendingRT_rti = new RenderTargetIdentifier(_GrassBendingRT_pid);
            ShaderTagId GrassBending_stid = new ShaderTagId("GrassBending");

            public override void Configure(CommandBuffer cmd, RenderTextureDescriptor cameraTextureDescriptor)
            {
                cmd.GetTemporaryRT(_GrassBendingRT_pid, new RenderTextureDescriptor(512, 512, RenderTextureFormat.R8, 0));
                ConfigureTarget(_GrassBendingRT_rti);
                ConfigureClear(ClearFlag.All, Color.white);
            }


            public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
            {
                if (!Grass.instance)
                {
                    Debug.LogWarning("InstancedIndirectGrassRenderer not found, abort GrassBendingRTPrePass's Execute");
                    return;
                }

                Vector3 camPos = Grass.instance.transform.position + new Vector3(0, 1, 0);
                Debug.DrawLine(camPos, camPos + Vector3.down * 1, Color.red, 0.1f);

                CommandBuffer cmd = CommandBufferPool.Get("GrassBendingRT");

                Matrix4x4 viewMatrix = Matrix4x4.TRS(Grass.instance.transform.position + new Vector3(0, 10, 0), Quaternion.LookRotation(-Vector3.up), new Vector3(1, 1, -1)).inverse;
                //ortho camera with 1:1 aspect, size = 50
                //float sizeX = Grass.instance.transform.localScale.x;
                //float sizeZ = Grass.instance.transform.localScale.z;
                float sizeX = 128;
                float sizeZ = 128;
                //Debug.DrawLine(camPos - new Vector3(sizeX, sizeZ, 2f), camPos + new Vector3(sizeX, sizeZ, 2f), Color.blue, 0.1f);
                Matrix4x4 projectionMatrix = Matrix4x4.Ortho(-sizeX, sizeX, -sizeZ, sizeZ, -10f, 10f);

                //override view & Projection matrix
                cmd.SetViewProjectionMatrices(viewMatrix, projectionMatrix);
                context.ExecuteCommandBuffer(cmd);

                //draw all trail renderer using SRP batching
                var drawSetting = CreateDrawingSettings(GrassBending_stid, ref renderingData, SortingCriteria.CommonTransparent);
                var filterSetting = new FilteringSettings(RenderQueueRange.all);
                context.DrawRenderers(renderingData.cullResults, ref drawSetting, ref filterSetting);

                //restore camera matrix
                cmd.Clear();
                cmd.SetViewProjectionMatrices(renderingData.cameraData.camera.worldToCameraMatrix, renderingData.cameraData.camera.projectionMatrix);

                //set global RT
                cmd.SetGlobalTexture(_GrassBendingRT_pid, new RenderTargetIdentifier(_GrassBendingRT_pid));

                context.ExecuteCommandBuffer(cmd);


                CommandBufferPool.Release(cmd);
            }

            /// Cleanup any allocated resources that were created during the execution of this render pass.
            public override void FrameCleanup(CommandBuffer cmd)
            {
                cmd.ReleaseTemporaryRT(_GrassBendingRT_pid);
            }
        }

        CustomRenderPass m_ScriptablePass;

        public override void Create()
        {
            m_ScriptablePass = new CustomRenderPass();
            Debug.Log("hat 111");
            // Configures where the render pass should be injected.
            m_ScriptablePass.renderPassEvent = RenderPassEvent.AfterRenderingPrePasses; //don't do RT switch when rendering _CameraColorTexture, so use AfterRenderingPrePasses
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            renderer.EnqueuePass(m_ScriptablePass);
        }
    }
}
