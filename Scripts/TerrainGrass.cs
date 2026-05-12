using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

//[ExecuteInEditMode]
namespace GrassSystem
{
    public class TerrainGrass : MonoBehaviour
    {
        #region Structs

        private struct Tile
        {
            public Terrain terrain;
            public Bounds bounds;
            public Vector2Int gridPosition;
            public float spaceMultiplier;
            public int xResolutionDivisor;
            public int zResolutionDivisor;

            public Tile(Terrain t, Bounds b, Vector2Int pos, float sMul, int xDiv, int zDiv)
            {
                terrain = t;
                bounds = b;
                gridPosition = pos;
                spaceMultiplier = sMul;
                xResolutionDivisor = xDiv;
                zResolutionDivisor = zDiv;
            }
        }

        [Serializable]
        public struct ClumpParametersStruct
        {
            public float pullToCentre;
            public float pointInSameDirection;
            public float baseHeight;
            public float heightRandom;
            public float baseWidth;
            public float widthRandom;
            public float baseTilt;
            public float tiltRandom;
            public float baseBend;
            public float bendRandom;
        }

        #endregion

        #region Shader Property IDs

        private static readonly int
            grassBladesBufferID = Shader.PropertyToID("_GrassBlades"),
            trianglesBufferID = Shader.PropertyToID("Triangles"),
            colorsBufferID = Shader.PropertyToID("Colors"),
            uvsBufferID = Shader.PropertyToID("Uvs"),

            //resolutionID = Shader.PropertyToID("_Resolution"),
            resolutionXID = Shader.PropertyToID("_ResolutionX"),
            resolutionYID = Shader.PropertyToID("_ResolutionY"),
            grassSpacingID = Shader.PropertyToID("_GrassSpacing"),
            jitterStrengthID = Shader.PropertyToID("_JitterStrength"),
            heightMapID = Shader.PropertyToID("HeightMap"),
            detailMapID = Shader.PropertyToID("DetailMap"),

            heightMapScaleID = Shader.PropertyToID("_HeightMapScale"),
            heightMapMultiplierID = Shader.PropertyToID("_HeightMapMultiplier"),
            terrainPositionID = Shader.PropertyToID("_terrainPosition"),
            tilePositionID = Shader.PropertyToID("_tilePosition"),

            distanceCullStartDistID = Shader.PropertyToID("_DistanceCullStartDist"),
            distanceCullEndDistID = Shader.PropertyToID("_DistanceCullEndDist"),
            worldSpaceCameraPositionID = Shader.PropertyToID("_WSpaceCameraPos"),
            clumpParametersID = Shader.PropertyToID("_ClumpParameters"),
            numClumpParametersID = Shader.PropertyToID("_NumClumpParameters"),
            windTexID = Shader.PropertyToID("WindTex"),
            localWindTexID = Shader.PropertyToID("LocalWindTex"),
            clumpTexID = Shader.PropertyToID("ClumpTex"),
            vpMatrixID = Shader.PropertyToID("_VP_MATRIX"),
            frustumCullNearOffsetID = Shader.PropertyToID("_FrustumCullNearOffset"),
            frustumCullEdgeOffsetID = Shader.PropertyToID("_FrustumCullEdgeOffset"),
            bigWindSpeedID = Shader.PropertyToID("_BigWindSpeed"),
            bigWindScaleID = Shader.PropertyToID("_BigWindScale"),
            bigWindRotateAmountID = Shader.PropertyToID("_BigWindRotateAmount"),
            localWindSpeedID = Shader.PropertyToID("_LocalWindSpeed"),
            localWindScaleID = Shader.PropertyToID("_LocalWindScale"),
            localWindRotateAmountID = Shader.PropertyToID("_LocalWindRotateAmount"),
            globalWindFacingAngleID = Shader.PropertyToID("_GlobalWindFacingAngle"),
            globalWindFacingContributionID = Shader.PropertyToID("_GlobalWindFacingContribution"),
            windControlID = Shader.PropertyToID("_WindControl"),
            distanceCullMinimumGrassAmountlID = Shader.PropertyToID("_DistanceCullMinimumGrassAmount"),
            timeID = Shader.PropertyToID("_Time"),
            clumpScaleID = Shader.PropertyToID("_ClumpScale");

        #endregion

        #region Header Fields

        [Header("Linked Objects")]
        [SerializeField]
        private ComputeShader computeShader;
        [SerializeField]
        private Material material;
        public Camera cam;
        //public Mesh originalMesh;

        [Header("Grass Placement")]
        [SerializeField, Range(0, 10)]
        public float jitterStrength;
        public float heightMapScale;
        public float heightMapMultiplier;

        [Header("Wind")]
        public Texture windTexture;
        public Texture localWindTexture;
        [Range(0f, 1f)]
        public float globalWindFacingContribution;
        public float globalWindFacingAngle;
        [SerializeField, Range(0, 1)]
        public float windControl;
        public float bigWindSpeed;
        public float bigWindScale;
        public float bigWindRotateAmount;
        public float localWindSpeed;
        public float localWindScale;
        public float localWindRotateAmount;

        [Header("Grass Shape")]
        public float vertexPlacementPower;

        [Header("Culling")]
        public float distanceCullStartDistance;
        public float distanceCullEndDistance;
        [Range(0f, 1f)]
        public float distanceCullMinimumGrassAmount;
        public bool distanceCullingEnabled;
        public float frustumCullNearOffset;
        public float frustumCullEdgeOffset;

        [Header("Clumping")]
        public int clumpTextureHeight;
        public int clumpTextureWidth;
        public Material clumpingVoronoiMaterial;
        public float clumpScale;
        public List<ClumpParametersStruct> clumpParameters;

        #endregion

        #region Private Fields

        private ComputeBuffer grassBladesBuffer;
        private ComputeBuffer meshTrianglesBuffer;
        private ComputeBuffer meshPositionsBuffer;
        private ComputeBuffer meshColorsBuffer;
        private ComputeBuffer meshUvsBuffer;
        private ComputeBuffer argsBuffer;
        private ComputeBuffer clumpParametersBuffer;
        private Texture2D clumpTexture;
        private const int ARGS_STRIDE = sizeof(int) * 5;
        private float grassSpacing;
        private Mesh clonedMesh;
        private ClumpParametersStruct[] clumpParametersArray;
        public int tileResolution = 32;
        public int tileCount = 10;
        private Bounds bounds;
        private List<Tile> visibleTiles = new List<Tile>();
        private float tileSizeX = 0, tileSizeZ = 0;
        private List<Terrain> terrains = new List<Terrain>();
        private List<Tile> tilesToRender = new List<Tile>();

        #endregion

        #region Unity Lifecycle

        void Awake()
        {
            Initialize();
        }

        void Start()
        {
            bounds = new Bounds(Vector3.zero, Vector3.one * 1000f);
        }

        void Update()
        {
            UpdateGrassTiles();
            UpdateGpuParameters();
        }

        void LateUpdate()
        {
            RenderGrass();
        }

        void OnDestroy()
        {
            DisposeBuffers();
            DestroyClumpTexture();
        }

        private void OnDrawGizmos()
        {
            DrawTileGizmos();
        }

        #endregion

        #region Initialization

        private void Initialize()
        {
            material = new Material(material); // Instance material to avoid modifying the original asset.
            CollectTerrains();
            if (terrains.Count > 0)
            {
                CalculateGrassSpacing(terrains[0]);
            }
            else
            {
                Debug.LogWarning("No terrains found. Grass rendering will not occur.");
                return; // Exit initialization if no terrains are found.
            }

            InitializeComputeBuffers();
            SetupMeshBuffers();
            CreateClumpTexture();
        }

        private void CollectTerrains()
        {
            Terrain[] childTerrains = GetComponentsInChildren<Terrain>(false); // Include inactive terrains.

            foreach (Terrain terrain in childTerrains)
            {
                // Ensure terrain is enabled and is not the parent object's own terrain.
                if (terrain.enabled && terrain.transform != this.transform)
                {
                    terrains.Add(terrain);
                }
            }
        }

        private void InitializeComputeBuffers()
        {
            int tileMax = 16 + 12;
            grassBladesBuffer = new ComputeBuffer(tileResolution * tileResolution * tileMax, sizeof(float) * 18, ComputeBufferType.Append);
            grassBladesBuffer.SetCounterValue(0);

            argsBuffer = new ComputeBuffer(1, ARGS_STRIDE, ComputeBufferType.IndirectArguments);

            clumpParametersBuffer = new ComputeBuffer(clumpParameters.Count, sizeof(float) * 10);
            UpdateClumpParametersBuffer(); // Initialize buffer data immediately after creation
        }


        private void SetupMeshBuffers()
        {
            clonedMesh = GrassMesh.CreateHighLODMesh();
            clonedMesh.name = "Grass Instance Mesh";

            CreateComputeBuffersForMesh();

            // Initialize args buffer with mesh triangle count. Instance count will be updated later in GPU.
            argsBuffer.SetData(new int[] { meshTrianglesBuffer.count, 0, 0, 0, 0 });
        }

        private void CreateComputeBuffersForMesh()
        {
            int[] triangles = clonedMesh.triangles;
            //Vector3[] positions = clonedMesh.vertices;
            Color[] colors = clonedMesh.colors;
            Vector2[] uvs = clonedMesh.uv;

            meshTrianglesBuffer = CreateBuffer<int>(triangles, sizeof(int));
            //meshPositionsBuffer = CreateBuffer<Vector3>(positions, sizeof(float) * 3);
            meshColorsBuffer = CreateBuffer<Color>(colors, sizeof(float) * 4);
            meshUvsBuffer = CreateBuffer<Vector2>(uvs, sizeof(float) * 2);

            material.SetBuffer(trianglesBufferID, meshTrianglesBuffer);
            //material.SetBuffer("Positions", meshPositionsBuffer);
            material.SetBuffer(colorsBufferID, meshColorsBuffer);
            material.SetBuffer(uvsBufferID, meshUvsBuffer);
            material.SetBuffer(grassBladesBufferID, grassBladesBuffer);
        }

        private ComputeBuffer CreateBuffer<T>(T[] data, int stride) where T : struct
        {
            ComputeBuffer buffer = new ComputeBuffer(data.Length, stride);
            buffer.SetData(data);
            return buffer;
        }


        private void CalculateGrassSpacing(Terrain terrain)
        {
            grassSpacing = terrain.terrainData.size.x / (tileCount * tileResolution);
        }

        private void CreateClumpTexture()
        {
            clumpingVoronoiMaterial.SetFloat("_NumClumpTypes", clumpParameters.Count);
            RenderTexture clumpVoronoiRenderTexture = RenderTexture.GetTemporary(clumpTextureWidth, clumpTextureHeight, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            Graphics.Blit(null, clumpVoronoiRenderTexture, clumpingVoronoiMaterial, 0);

            RenderTexture.active = clumpVoronoiRenderTexture;
            clumpTexture = new Texture2D(clumpTextureWidth, clumpTextureHeight, TextureFormat.RGBAHalf, false, true);
            clumpTexture.filterMode = FilterMode.Point;
            clumpTexture.ReadPixels(new Rect(0, 0, clumpTextureWidth, clumpTextureHeight), 0, 0, true);
            clumpTexture.Apply();
            RenderTexture.active = null;

            RenderTexture.ReleaseTemporary(clumpVoronoiRenderTexture);
        }

        #endregion

        #region Update

        private void UpdateGrassTiles()
        {
            tilesToRender.Clear();

            foreach (Terrain terrain in terrains)
            {
                UpdateSurroundingTilesForTerrain(terrain);
            }

            UpdateVisibleTiles();
        }

        private void UpdateSurroundingTilesForTerrain(Terrain terrain)
        {
            Vector3 terrainSize = terrain.terrainData.size;
            tileSizeZ = tileSizeX = terrainSize.x / tileCount;

            Vector3 cameraPositionInTerrainSpace = cam.transform.position - terrain.transform.position;
            int cameraTileXIndex = Mathf.FloorToInt(cameraPositionInTerrainSpace.x / tileSizeX);
            int cameraTileZIndex = Mathf.FloorToInt(cameraPositionInTerrainSpace.z / tileSizeZ);

            HashSet<Vector2Int> mergedTileGridPositions = new HashSet<Vector2Int>();

            // Iterate over an 8x8 grid around the camera tile.
            for (int xIndex = cameraTileXIndex - 3; xIndex <= cameraTileXIndex + 4; xIndex++)
            {
                for (int zIndex = cameraTileZIndex - 3; zIndex <= cameraTileZIndex + 4; zIndex++)
                {
                    Vector2Int currentGridPosition = new Vector2Int(xIndex, zIndex);

                    // Center 4x4 tiles are rendered as standard tiles.
                    if (IsStandardTile(xIndex, cameraTileXIndex) && IsStandardTile(zIndex, cameraTileZIndex) && IsTileWithinTerrainBounds(xIndex, zIndex))
                    {
                        AddStandardTile(terrain, currentGridPosition);
                    }
                    else
                    {
                        (Vector2Int mergedTileStartPosition, bool isMerged) = CalculateMergedTileStartPosition(xIndex, zIndex, cameraTileXIndex, cameraTileZIndex);
                        if (isMerged)
                        {
                            mergedTileGridPositions.Add(mergedTileStartPosition);
                        }
                    }
                }
            }
            AddMergedTiles(terrain, mergedTileGridPositions);
        }

        private bool IsStandardTile(int tileIndex, int cameraTileIndex)
        {
            return tileIndex >= cameraTileIndex - 1 && tileIndex <= cameraTileIndex + 2;
        }

        private bool IsTileWithinTerrainBounds(int xIndex, int zIndex)
        {
            return xIndex >= 0 && xIndex < tileCount && zIndex >= 0 && zIndex < tileCount;
        }

        private (Vector2Int, bool) CalculateMergedTileStartPosition(int xIndex, int zIndex, int cameraTileXIndex, int cameraTileZIndex)
        {
            Vector2Int mergedStartPos = Vector2Int.zero;
            bool isMerged = false;

            // Leftmost two columns (cx-3, cx-2)
            if (xIndex <= cameraTileXIndex - 2)
            {
                int startZIndex = cameraTileZIndex - 3;
                int groupZIndex = (zIndex - startZIndex) / 2;
                mergedStartPos = new Vector2Int(cameraTileXIndex - 3, startZIndex + groupZIndex * 2);
                isMerged = true;
            }
            // Rightmost two columns (cx+3, cx+4)
            else if (xIndex >= cameraTileXIndex + 3)
            {
                int startZIndex = cameraTileZIndex - 3;
                int groupZIndex = (zIndex - startZIndex) / 2;
                mergedStartPos = new Vector2Int(cameraTileXIndex + 3, startZIndex + groupZIndex * 2);
                isMerged = true;
            }
            // Topmost two rows in the central columns (cy-3, cy-2)
            else if (zIndex <= cameraTileZIndex - 2 && IsStandardTile(xIndex, cameraTileXIndex))
            {
                int startXIndex = cameraTileXIndex - 1;
                int groupXIndex = (xIndex - startXIndex) / 2;
                mergedStartPos = new Vector2Int(startXIndex + groupXIndex * 2, cameraTileZIndex - 3);
                isMerged = true;
            }
            // Bottommost two rows in the central columns (cy+3, cy+4)
            else if (zIndex >= cameraTileZIndex + 3 && IsStandardTile(xIndex, cameraTileXIndex))
            {
                int startXIndex = cameraTileXIndex - 1;
                int groupXIndex = (xIndex - startXIndex) / 2;
                mergedStartPos = new Vector2Int(startXIndex + groupXIndex * 2, cameraTileZIndex + 3);
                isMerged = true;
            }

            return (mergedStartPos, isMerged);
        }


        private void AddStandardTile(Terrain terrain, Vector2Int gridPosition)
        {
            Bounds tileBounds = CalculateTileBounds(terrain, gridPosition.x, gridPosition.y, 1, 1);
            tilesToRender.Add(new Tile(terrain, tileBounds, gridPosition, 1f, 1, 1)); // spaceMul = 1, resolution divisors = 1
        }


        private void AddMergedTiles(Terrain terrain, HashSet<Vector2Int> mergedTileGridPositions)
        {
            foreach (Vector2Int gridPosition in mergedTileGridPositions)
            {
                // Skip tiles outside of the overall terrain bounds (allowing some overlap for merged tiles at edges)
                if (gridPosition.x <= -2 || gridPosition.x >= tileCount || gridPosition.y <= -2 || gridPosition.y >= tileCount) continue;


                int xResolutionDivisor = 1;
                int zResolutionDivisor = 1;
                int posX = gridPosition.x;
                int posY = gridPosition.y;

                // Handle edge case clipping for merged tiles.
                if (gridPosition.x == -1) { xResolutionDivisor = 2; posX = 0; }
                if (gridPosition.x == tileCount - 1) { xResolutionDivisor = 2; }
                if (gridPosition.y == -1) { zResolutionDivisor = 2; posY = 0; }
                if (gridPosition.y == tileCount - 1) { zResolutionDivisor = 2; }


                Bounds mergedBounds = CalculateTileBounds(terrain, posX, posY, 2f / xResolutionDivisor, 2f / zResolutionDivisor); //Note division here
                tilesToRender.Add(new Tile(terrain, mergedBounds, new Vector2Int(posX, posY), 2f, xResolutionDivisor, zResolutionDivisor)); // spaceMul = 2, resolution divisors potentially 2
            }
        }


        private Bounds CalculateTileBounds(Terrain terrain, float tileXIndex, float tileZIndex, float tileScaleX, float tileScaleZ)
        {
            return new Bounds
            {
                min = terrain.transform.position + new Vector3(tileXIndex * tileSizeX, -100f, tileZIndex * tileSizeZ),
                max = terrain.transform.position + new Vector3((tileXIndex + tileScaleX) * tileSizeX, 800f, (tileZIndex + tileScaleZ) * tileSizeZ)
            };
        }


        private void UpdateVisibleTiles()
        {
            visibleTiles.Clear();
            Plane[] frustumPlanes = GeometryUtility.CalculateFrustumPlanes(Camera.main);

            foreach (Tile tile in tilesToRender)
            {
                if (GeometryUtility.TestPlanesAABB(frustumPlanes, tile.bounds))
                {
                    visibleTiles.Add(tile);
                }
            }
        }

        #endregion

        #region GPU Parameter Update and Rendering

        private void UpdateGpuParameters()
        {
            grassBladesBuffer.SetCounterValue(0); // Reset buffer counter each frame.

            computeShader.SetVector(worldSpaceCameraPositionID, cam.transform.position);

            // Calculate and set View-Projection matrix for culling and rendering in shader.
            Matrix4x4 projectionMatrix = GL.GetGPUProjectionMatrix(cam.projectionMatrix, false);
            Matrix4x4 viewProjectionMatrix = projectionMatrix * cam.worldToCameraMatrix;
            computeShader.SetMatrix(vpMatrixID, viewProjectionMatrix);
            computeShader.SetFloat(timeID, Time.timeSinceLevelLoad);

            foreach (Tile tile in visibleTiles)
            {
                SetupComputeShaderForTile(tile); // Per-tile shader setup.

                // Dispatch compute shader to generate grass blades for this tile.
                int threadGroupsX = Mathf.CeilToInt(tileResolution / (8f * tile.xResolutionDivisor));
                int threadGroupsZ = Mathf.CeilToInt(tileResolution / (8f * tile.zResolutionDivisor));

                computeShader.Dispatch(0, threadGroupsX, threadGroupsZ, 1);
            }
        }

        private void SetupComputeShaderForTile(Tile tile)
        {
            Terrain terrain = tile.terrain;

            // Toggle distance culling keyword based on bool. Less string allocation.
            if (distanceCullingEnabled)
            {
                computeShader.EnableKeyword("DISTANCE_CULL_ENABLED");
            }
            else
            {
                computeShader.DisableKeyword("DISTANCE_CULL_ENABLED");
            }

            //computeShader.SetInt(resolutionID, tileResolution);
            computeShader.SetInt(resolutionXID, tileResolution / tile.xResolutionDivisor);
            computeShader.SetInt(resolutionYID, tileResolution / tile.zResolutionDivisor);
            computeShader.SetFloat(jitterStrengthID, jitterStrength);
            computeShader.SetVector(terrainPositionID, terrain.transform.position); // Used to sample heightmap correctly in world space.
            computeShader.SetTexture(0, heightMapID, terrain.terrainData.heightmapTexture);
            computeShader.SetTexture(0, detailMapID, terrain.terrainData.alphamapTextures[0]);
            computeShader.SetBuffer(0, grassBladesBufferID, grassBladesBuffer);

            // Terrain Data
            computeShader.SetFloat(heightMapScaleID, terrain.terrainData.size.x);
            computeShader.SetFloat(heightMapMultiplierID, terrain.terrainData.size.y);

            // Wind Textures
            computeShader.SetTexture(0, windTexID, windTexture);
            computeShader.SetTexture(0, localWindTexID, localWindTexture);

            // Clumping Data
            UpdateClumpParametersBuffer(); // Ensure clump parameter buffer is up-to-date before each dispatch.
            computeShader.SetBuffer(0, clumpParametersID, clumpParametersBuffer);
            computeShader.SetFloat(numClumpParametersID, clumpParameters.Count);
            computeShader.SetTexture(0, clumpTexID, clumpTexture);

            // Culling Parameters
            computeShader.SetFloat(distanceCullStartDistID, distanceCullStartDistance);
            computeShader.SetFloat(distanceCullEndDistID, distanceCullEndDistance);
            computeShader.SetFloat(distanceCullMinimumGrassAmountlID, distanceCullMinimumGrassAmount);
            computeShader.SetFloat(frustumCullNearOffsetID, frustumCullNearOffset);
            computeShader.SetFloat(frustumCullEdgeOffsetID, frustumCullEdgeOffset);

            // Wind Parameters
            computeShader.SetFloat(bigWindSpeedID, bigWindSpeed);
            computeShader.SetFloat(bigWindScaleID, bigWindScale);
            computeShader.SetFloat(bigWindRotateAmountID, bigWindRotateAmount);
            computeShader.SetFloat(localWindSpeedID, localWindSpeed);
            computeShader.SetFloat(localWindScaleID, localWindScale);
            computeShader.SetFloat(localWindRotateAmountID, localWindRotateAmount);
            computeShader.SetFloat(globalWindFacingAngleID, globalWindFacingAngle);
            computeShader.SetFloat(globalWindFacingContributionID, globalWindFacingContribution);
            computeShader.SetFloat(windControlID, windControl);
            computeShader.SetFloat(clumpScaleID, clumpScale);


            computeShader.SetFloat(grassSpacingID, grassSpacing * tile.spaceMultiplier); // Tile specific grass spacing.
            computeShader.SetVector(tilePositionID, tile.bounds.min); // Tile world position for grass placement.
        }


        private void UpdateClumpParametersBuffer()
        {
            if (clumpParameters.Count > 0)
            {
                if (clumpParametersArray == null || clumpParametersArray.Length != clumpParameters.Count)
                {
                    clumpParametersArray = new ClumpParametersStruct[clumpParameters.Count];
                }
                clumpParameters.CopyTo(clumpParametersArray); // More efficient than loop for List to Array copy.
                clumpParametersBuffer.SetData(clumpParametersArray);
            }
        }


        private void RenderGrass()
        {
            ComputeBuffer.CopyCount(grassBladesBuffer, argsBuffer, sizeof(int)); // Get grass blade count from compute shader.
            //material.SetBuffer(grassBladesBufferID, grassBladesBuffer);
            material.SetVector(worldSpaceCameraPositionID, cam.transform.position); // Camera position for culling and shaders.
            material.SetFloat(windControlID, windControl); // Wind control parameter for shader.


            // Render grass using procedural indirect draw, utilizing compute buffer for instances.
            Graphics.DrawProceduralIndirect(material, bounds, MeshTopology.Triangles, argsBuffer,
                0, null, null, UnityEngine.Rendering.ShadowCastingMode.Off, true, gameObject.layer);
        }

        #endregion

        #region Cleanup and Debug

        private void DisposeBuffers()
        {
            DisposeBuffer(grassBladesBuffer);
            DisposeBuffer(clumpParametersBuffer);
            DisposeBuffer(meshTrianglesBuffer);
            //DisposeBuffer(meshPositionsBuffer);
            DisposeBuffer(meshColorsBuffer);
            DisposeBuffer(meshUvsBuffer);
            DisposeBuffer(argsBuffer);
        }

        private void DisposeBuffer(ComputeBuffer buffer)
        {
            if (buffer != null)
            {
                buffer.Dispose();
                buffer = null;
            }
        }


        private void DestroyClumpTexture()
        {
            if (clumpTexture != null)
            {
                Destroy(clumpTexture);
                clumpTexture = null;
            }
        }


        private void DrawTileGizmos()
        {
            Color gizmoColor = Color.cyan;
            gizmoColor.a = 0.5f;
            Gizmos.color = gizmoColor;

            foreach (Tile tile in visibleTiles)
            {
                Gizmos.DrawCube(tile.bounds.center, tile.bounds.size);
            }
        }

        void DebugGrassBladeCount()
        {
            DebugCount("Grass Blade Count: ");
        }


        void DebugCount(string debugStr)
        {
            // Get current count from the append buffer.
            ComputeBuffer countBuffer = new ComputeBuffer(1, sizeof(int), ComputeBufferType.IndirectArguments);
            ComputeBuffer.CopyCount(grassBladesBuffer, countBuffer, 0);

            int[] counter = new int[1];
            countBuffer.GetData(counter);
            int actualCount = counter[0];

            Debug.Log(debugStr + actualCount);

            countBuffer.Dispose();
        }

        //void OnGUI()
        //{
        //    // 计算居中位置（示例：贴图尺寸为200x200）
        //    float width = 200;
        //    float height = 200;
        //    float x = (Screen.width - width) / 2;
        //    float y = (Screen.height - height) / 2;

        //    // 绘制贴图，并保持比例缩放
        //    GUI.DrawTexture(
        //        new Rect(x, y, width, height),
        //        terrains[1].terrainData.heightmapTexture,
        //        ScaleMode.ScaleToFit,
        //        true // 启用Alpha通道混合（如果贴图有透明部分）
        //    );
        //}

        #endregion
    }
}