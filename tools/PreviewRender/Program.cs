using System.Numerics;
using AeroflyConv.Core.Media;
using AeroflyConv.Core.Textures;
using Silk.NET.Core.Native;
using Silk.NET.Vulkan;
using VkBuffer = Silk.NET.Vulkan.Buffer;
using Vertex = PreviewRender.ObjLoader.Vertex;

namespace PreviewRender;

/// <summary>
/// Off-screen Vulkan harness for the Aircraft Converter preview shaders. Research tool: it loads
/// <c>lads_standard.vert/frag</c> from the user's own converter install, renders one frame of a
/// model into an RGBA image and writes a PNG so the layout assumptions can be checked against an
/// official <c>preview.ttx</c>.
/// </summary>
internal static unsafe class Program
{
    private const int Size = 2048;

    private static Vk _vk = null!;
    private static Instance _instance;
    private static PhysicalDevice _physical;
    private static Device _device;
    private static Queue _queue;
    private static uint _queueFamily;
    private static string _shaderFolder = "";
    private static string _debugShader = "";
    private static bool _noDepth;

    private static int Main(string[] args)
    {
        string shaders = @"C:\Users\17353\Downloads\Aerofly FS 4 Aircraft Converter\shader_vulkan";
        string objPath = "";
        string ttxPath = "";
        string outPath = "render.png";
        float yaw = 35f, pitch = 18f, distance = 3.2f;
        List<(int Offset, float Value)> overrides = [];
        List<(int Offset, float Value)> materialOverrides = [];

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--shaders": shaders = args[++i]; break;
                case "--obj": objPath = args[++i]; break;
                case "--ttx": ttxPath = args[++i]; break;
                case "-o": outPath = args[++i]; break;
                case "--yaw": yaw = float.Parse(args[++i]); break;
                case "--pitch": pitch = float.Parse(args[++i]); break;
                case "--dist": distance = float.Parse(args[++i]); break;
                case "--debug-shader": _debugShader = args[++i]; break;
                case "--no-depth": _noDepth = true; break;
                case "--set2":
                {
                    string[] pair2 = args[++i].Split(new[] { '=' });
                    materialOverrides.Add((int.Parse(pair2[0]), float.Parse(pair2[1], System.Globalization.CultureInfo.InvariantCulture)));
                    break;
                }
                case "--set":
                {
                    string[] pair = args[++i].Split('=');
                    overrides.Add((int.Parse(pair[0]), float.Parse(pair[1], System.Globalization.CultureInfo.InvariantCulture)));
                    break;
                }
            }
        }

        if (objPath.Length == 0)
        {
            Console.Error.WriteLine("usage: PreviewRender --obj model.obj [--ttx tex.ttx] [-o out.png] [--yaw deg] [--pitch deg] [--dist scale]");
            return 2;
        }

        Console.WriteLine($"debug={_debugShader} noDepth={_noDepth}");
        _shaderFolder = shaders;
        List<Vertex> vertices = ObjLoader.Load(objPath, out Vector3 min, out Vector3 max);
        Console.WriteLine($"model: {vertices.Count:N0} vertices, bounds {min} .. {max}");

        byte[] texture = [255, 255, 255, 255];
        int textureWidth = 1, textureHeight = 1;
        if (ttxPath.Length > 0 && File.Exists(ttxPath))
        {
            if (ttxPath.EndsWith(".ttx", StringComparison.OrdinalIgnoreCase))
            {
                DecodedTexture decoded = TtxFile.Decode(File.ReadAllBytes(ttxPath));
                texture = decoded.Rgba;
                textureWidth = decoded.Width;
                textureHeight = decoded.Height;
            }
            else
            {
                Console.Error.WriteLine("only .ttx textures are supported; convert the PNG with HorizonConverter -m png2ttx first");
                return 3;
            }
            Console.WriteLine($"texture: {textureWidth}x{textureHeight}");
        }

        CreateInstance();
        PickDevice();
        CreateDevice();

        byte[] pixels = Render(vertices, min, max, texture, textureWidth, textureHeight, yaw, pitch, distance, overrides, materialOverrides);
        ImageIo.SavePng(outPath, pixels, Size, Size, withAlpha: true);
        double sum = 0;
        for (int i = 0; i < pixels.Length; i += 4) sum += (pixels[i] + pixels[i + 1] + pixels[i + 2]) / 3.0;
        Console.WriteLine($"brightness: {sum / (pixels.Length / 4.0) / 255.0:F4}");
        Console.WriteLine("wrote " + outPath);
        return 0;
    }

    // ---------------------------------------------------------------- Vulkan setup

    private static void CreateInstance()
    {
        _vk = Vk.GetApi();
        ApplicationInfo app = new()
        {
            SType = StructureType.ApplicationInfo,
            PApplicationName = (byte*)SilkMarshal.StringToPtr("PreviewRender"),
            ApplicationVersion = 1,
            PEngineName = (byte*)SilkMarshal.StringToPtr("none"),
            EngineVersion = 1,
            ApiVersion = Vk.Version12,
        };
        InstanceCreateInfo ci = new() { SType = StructureType.InstanceCreateInfo, PApplicationInfo = &app };
        Check(_vk.CreateInstance(&ci, null, out _instance), "vkCreateInstance");
    }

    private static void PickDevice()
    {
        uint count = 0;
        Check(_vk.EnumeratePhysicalDevices(_instance, &count, null));
        PhysicalDevice[] devices = new PhysicalDevice[count];
        fixed (PhysicalDevice* p = devices) Check(_vk.EnumeratePhysicalDevices(_instance, &count, p));

        foreach (PhysicalDevice dev in devices)
        {
            uint qCount = 0;
            _vk.GetPhysicalDeviceQueueFamilyProperties(dev, &qCount, null);
            QueueFamilyProperties[] props = new QueueFamilyProperties[qCount];
            fixed (QueueFamilyProperties* p = props) _vk.GetPhysicalDeviceQueueFamilyProperties(dev, &qCount, p);
            for (uint i = 0; i < qCount; i++)
            {
                if ((props[i].QueueFlags & QueueFlags.GraphicsBit) == 0) continue;
                _physical = dev;
                _queueFamily = i;
                PhysicalDeviceProperties info;
                _vk.GetPhysicalDeviceProperties(dev, &info);
                Console.WriteLine("gpu: " + SilkMarshal.PtrToString((nint)info.DeviceName));
                return;
            }
        }
        throw new InvalidOperationException("no Vulkan device with a graphics queue");
    }

    private static void CreateDevice()
    {
        float priority = 1f;
        DeviceQueueCreateInfo qci = new()
        {
            SType = StructureType.DeviceQueueCreateInfo,
            QueueFamilyIndex = _queueFamily,
            QueueCount = 1,
            PQueuePriorities = &priority,
        };
        DeviceCreateInfo ci = new()
        {
            SType = StructureType.DeviceCreateInfo,
            QueueCreateInfoCount = 1,
            PQueueCreateInfos = &qci,
        };
        Check(_vk.CreateDevice(_physical, &ci, null, out _device), "vkCreateDevice");
        _vk.GetDeviceQueue(_device, _queueFamily, 0, out _queue);
    }

    // ---------------------------------------------------------------- render

    private static byte[] Render(List<Vertex> vertices, Vector3 min, Vector3 max, byte[] texture, int textureWidth, int textureHeight, float yawDeg, float pitchDeg, float distance, List<(int Offset, float Value)> overrides, List<(int Offset, float Value)> materialOverrides)
    {
        ulong vertexBytes = (ulong)(vertices.Count * sizeof(Vertex));
        VkBuffer vertexBuffer = CreateBuffer(vertexBytes, BufferUsageFlags.VertexBufferBit, out DeviceMemory vertexMemory);
        WriteArray(vertexMemory, vertices.ToArray(), vertexBytes);

        byte[] ubo = BuildUniforms(overrides);
        VkBuffer uboBuffer = CreateBuffer((ulong)ubo.Length, BufferUsageFlags.UniformBufferBit, out DeviceMemory uboMemory);
        WriteBytes(uboMemory, ubo);

        byte[] objectUbo = new byte[128];
        foreach ((int slot, float slotValue) in materialOverrides)
        {
            if (slot >= 0 && slot + 4 <= objectUbo.Length) BitConverter.GetBytes(slotValue).CopyTo(objectUbo, slot);
        }
        VkBuffer objectBuffer = CreateBuffer((ulong)objectUbo.Length, BufferUsageFlags.UniformBufferBit, out DeviceMemory objectMemory);
        WriteBytes(objectMemory, objectUbo);

        Image colorImage = CreateColorTarget(out DeviceMemory colorMemory, out ImageView colorView);
        Image depthImage = CreateDepthTarget(out DeviceMemory depthMemory, out ImageView depthView);

        AttachmentDescription colorAttachment = new()
        {
            Format = Format.R8G8B8A8Unorm,
            Samples = SampleCountFlags.Count1Bit,
            LoadOp = AttachmentLoadOp.Clear,
            StoreOp = AttachmentStoreOp.Store,
            StencilLoadOp = AttachmentLoadOp.DontCare,
            StencilStoreOp = AttachmentStoreOp.DontCare,
            InitialLayout = ImageLayout.Undefined,
            FinalLayout = ImageLayout.General,
        };
        AttachmentDescription depthAttachment = colorAttachment;
        depthAttachment.Format = Format.D32Sfloat;
        depthAttachment.FinalLayout = ImageLayout.DepthStencilAttachmentOptimal;

        AttachmentReference colorRef = new() { Attachment = 0, Layout = ImageLayout.ColorAttachmentOptimal };
        AttachmentReference depthRef = new() { Attachment = 1, Layout = ImageLayout.DepthStencilAttachmentOptimal };
        SubpassDescription subpass = new()
        {
            PipelineBindPoint = PipelineBindPoint.Graphics,
            ColorAttachmentCount = 1,
            PColorAttachments = &colorRef,
            PDepthStencilAttachment = &depthRef,
        };
        SubpassDependency dependency = new()
        {
            SrcSubpass = Vk.SubpassExternal,
            DstSubpass = 0,
            SrcStageMask = PipelineStageFlags.ColorAttachmentOutputBit | PipelineStageFlags.EarlyFragmentTestsBit,
            DstStageMask = PipelineStageFlags.ColorAttachmentOutputBit | PipelineStageFlags.EarlyFragmentTestsBit,
            DstAccessMask = AccessFlags.ColorAttachmentWriteBit | AccessFlags.DepthStencilAttachmentWriteBit,
        };
        AttachmentDescription* attachments = stackalloc AttachmentDescription[2];
        attachments[0] = colorAttachment;
        attachments[1] = depthAttachment;
        RenderPassCreateInfo rpInfo = new()
        {
            SType = StructureType.RenderPassCreateInfo,
            AttachmentCount = 2,
            PAttachments = attachments,
            SubpassCount = 1,
            PSubpasses = &subpass,
            DependencyCount = 1,
            PDependencies = &dependency,
        };
        Check(_vk.CreateRenderPass(_device, &rpInfo, null, out RenderPass renderPass), "vkCreateRenderPass");

        ImageView* views = stackalloc ImageView[2];
        views[0] = colorView;
        views[1] = depthView;
        FramebufferCreateInfo fbInfo = new()
        {
            SType = StructureType.FramebufferCreateInfo,
            RenderPass = renderPass,
            AttachmentCount = 2,
            PAttachments = views,
            Width = Size,
            Height = Size,
            Layers = 1,
        };
        Check(_vk.CreateFramebuffer(_device, &fbInfo, null, out Framebuffer framebuffer), "vkCreateFramebuffer");

        DescriptorSetLayoutBinding* bindings = stackalloc DescriptorSetLayoutBinding[12];
        bindings[0] = BufferBinding(0, ShaderStageFlags.FragmentBit);
        for (int i = 0; i < 10; i++) bindings[i + 1] = ImageBinding((uint)i, ShaderStageFlags.FragmentBit);
        bindings[11] = BufferBinding(0, ShaderStageFlags.FragmentBit | ShaderStageFlags.VertexBit);

        DescriptorSetLayout set0 = CreateSetLayout(bindings, 1);
        DescriptorSetLayout set1 = CreateSetLayout(bindings + 1, 10);
        DescriptorSetLayout set2 = CreateSetLayout(bindings + 11, 1);

        DescriptorSetLayout* layouts = stackalloc DescriptorSetLayout[3];
        layouts[0] = set0;
        layouts[1] = set1;
        layouts[2] = set2;
        PushConstantRange push = new() { StageFlags = ShaderStageFlags.VertexBit, Offset = 0, Size = 128 };
        PipelineLayoutCreateInfo plInfo = new()
        {
            SType = StructureType.PipelineLayoutCreateInfo,
            SetLayoutCount = 3,
            PSetLayouts = layouts,
            PushConstantRangeCount = 1,
            PPushConstantRanges = &push,
        };
        Check(_vk.CreatePipelineLayout(_device, &plInfo, null, out PipelineLayout pipelineLayout), "vkCreatePipelineLayout");

        ShaderModule vert = LoadShader(Path.Combine(_shaderFolder, "lads_standard.vert.spv"));
        ShaderModule frag = _debugShader.Length > 0
            ? LoadShaderFromBytes(SpirvBuilder.Build(_debugShader), "debug:" + _debugShader)
            : LoadShader(Path.Combine(_shaderFolder, "lads_standard.frag.spv"));
        byte* mainName = (byte*)SilkMarshal.StringToPtr("main");

        PipelineShaderStageCreateInfo* stages = stackalloc PipelineShaderStageCreateInfo[2];
        stages[0] = new PipelineShaderStageCreateInfo
        {
            SType = StructureType.PipelineShaderStageCreateInfo,
            Stage = ShaderStageFlags.VertexBit,
            Module = vert,
            PName = mainName,
        };
        stages[1] = stages[0];
        stages[1].Stage = ShaderStageFlags.FragmentBit;
        stages[1].Module = frag;

        VertexInputBindingDescription binding = new()
        {
            Binding = 0,
            Stride = (uint)sizeof(Vertex),
            InputRate = VertexInputRate.Vertex,
        };
        VertexInputAttributeDescription* attrs = stackalloc VertexInputAttributeDescription[3];
        attrs[0] = new VertexInputAttributeDescription { Location = 0, Binding = 0, Format = Format.R32G32B32Sfloat, Offset = 0 };
        attrs[1] = new VertexInputAttributeDescription { Location = 1, Binding = 0, Format = Format.R32G32B32Sfloat, Offset = 12 };
        attrs[2] = new VertexInputAttributeDescription { Location = 2, Binding = 0, Format = Format.R32G32Sfloat, Offset = 24 };
        PipelineVertexInputStateCreateInfo vertexInput = new()
        {
            SType = StructureType.PipelineVertexInputStateCreateInfo,
            VertexBindingDescriptionCount = 1,
            PVertexBindingDescriptions = &binding,
            VertexAttributeDescriptionCount = 3,
            PVertexAttributeDescriptions = attrs,
        };
        PipelineInputAssemblyStateCreateInfo assembly = new()
        {
            SType = StructureType.PipelineInputAssemblyStateCreateInfo,
            Topology = PrimitiveTopology.TriangleList,
        };
        Viewport viewport = new() { Width = Size, Height = Size, MaxDepth = 1 };
        Rect2D scissor = new() { Extent = new Extent2D(Size, Size) };
        PipelineViewportStateCreateInfo viewportState = new()
        {
            SType = StructureType.PipelineViewportStateCreateInfo,
            ViewportCount = 1,
            PViewports = &viewport,
            ScissorCount = 1,
            PScissors = &scissor,
        };
        PipelineRasterizationStateCreateInfo raster = new()
        {
            SType = StructureType.PipelineRasterizationStateCreateInfo,
            PolygonMode = PolygonMode.Fill,
            CullMode = CullModeFlags.None,
            FrontFace = FrontFace.CounterClockwise,
            LineWidth = 1,
        };
        PipelineMultisampleStateCreateInfo multisample = new()
        {
            SType = StructureType.PipelineMultisampleStateCreateInfo,
            RasterizationSamples = SampleCountFlags.Count1Bit,
        };
        PipelineDepthStencilStateCreateInfo depth = new()
        {
            SType = StructureType.PipelineDepthStencilStateCreateInfo,
            DepthTestEnable = !_noDepth,
            DepthWriteEnable = true,
            DepthCompareOp = CompareOp.LessOrEqual,
        };
        PipelineColorBlendAttachmentState blendAttachment = new()
        {
            BlendEnable = false,
            ColorWriteMask = ColorComponentFlags.RBit | ColorComponentFlags.GBit |
                            ColorComponentFlags.BBit | ColorComponentFlags.ABit,
        };
        PipelineColorBlendStateCreateInfo blend = new()
        {
            SType = StructureType.PipelineColorBlendStateCreateInfo,
            AttachmentCount = 1,
            PAttachments = &blendAttachment,
        };
        GraphicsPipelineCreateInfo gpInfo = new()
        {
            SType = StructureType.GraphicsPipelineCreateInfo,
            StageCount = 2,
            PStages = stages,
            PVertexInputState = &vertexInput,
            PInputAssemblyState = &assembly,
            PViewportState = &viewportState,
            PRasterizationState = &raster,
            PMultisampleState = &multisample,
            PDepthStencilState = &depth,
            PColorBlendState = &blend,
            Layout = pipelineLayout,
            RenderPass = renderPass,
        };
        Check(_vk.CreateGraphicsPipelines(_device, default, 1, &gpInfo, null, out Pipeline pipeline), "vkCreateGraphicsPipelines");

        DescriptorPoolSize* poolSizes = stackalloc DescriptorPoolSize[2];
        poolSizes[0] = new DescriptorPoolSize { Type = DescriptorType.UniformBuffer, DescriptorCount = 2 };
        poolSizes[1] = new DescriptorPoolSize { Type = DescriptorType.CombinedImageSampler, DescriptorCount = 10 };
        DescriptorPoolCreateInfo dpInfo = new()
        {
            SType = StructureType.DescriptorPoolCreateInfo,
            MaxSets = 3,
            PoolSizeCount = 2,
            PPoolSizes = poolSizes,
        };
        Check(_vk.CreateDescriptorPool(_device, &dpInfo, null, out DescriptorPool pool), "vkCreateDescriptorPool");

        DescriptorSetLayout* setLayouts = stackalloc DescriptorSetLayout[3];
        setLayouts[0] = set0;
        setLayouts[1] = set1;
        setLayouts[2] = set2;
        DescriptorSetAllocateInfo allocInfo = new()
        {
            SType = StructureType.DescriptorSetAllocateInfo,
            DescriptorPool = pool,
            DescriptorSetCount = 3,
            PSetLayouts = setLayouts,
        };
        DescriptorSet* sets = stackalloc DescriptorSet[3];
        Check(_vk.AllocateDescriptorSets(_device, &allocInfo, sets), "vkAllocateDescriptorSets");

        DescriptorBufferInfo uboInfo = new() { Buffer = uboBuffer, Offset = 0, Range = (ulong)ubo.Length };
        DescriptorBufferInfo objectInfo = new() { Buffer = objectBuffer, Offset = 0, Range = (ulong)objectUbo.Length };

        WriteDescriptorSet uboWrite = new()
        {
            SType = StructureType.WriteDescriptorSet,
            DstSet = sets[0],
            DstBinding = 0,
            DescriptorType = DescriptorType.UniformBuffer,
            DescriptorCount = 1,
            PBufferInfo = &uboInfo,
        };
        _vk.UpdateDescriptorSets(_device, 1, &uboWrite, 0, null);

        WriteDescriptorSet objectWrite = uboWrite;
        objectWrite.DstSet = sets[2];
        objectWrite.PBufferInfo = &objectInfo;
        _vk.UpdateDescriptorSets(_device, 1, &objectWrite, 0, null);

        ImageView imageView = CreateTexture(texture, textureWidth, textureHeight);
        Sampler sampler = CreateSampler();
        for (int i = 0; i < 10; i++)
        {
            // The image info lives on the stack, so every binding needs its own update call.
            DescriptorImageInfo imageInfo = new()
            {
                ImageView = imageView,
                Sampler = sampler,
                ImageLayout = ImageLayout.ShaderReadOnlyOptimal,
            };
            WriteDescriptorSet imageWrite = new()
            {
                SType = StructureType.WriteDescriptorSet,
                DstSet = sets[1],
                DstBinding = (uint)i,
                DescriptorType = DescriptorType.CombinedImageSampler,
                DescriptorCount = 1,
                PImageInfo = &imageInfo,
            };
            _vk.UpdateDescriptorSets(_device, 1, &imageWrite, 0, null);
        }

        CommandPoolCreateInfo cpInfo = new()
        {
            SType = StructureType.CommandPoolCreateInfo,
            QueueFamilyIndex = _queueFamily,
            Flags = CommandPoolCreateFlags.ResetCommandBufferBit,
        };
        Check(_vk.CreateCommandPool(_device, &cpInfo, null, out CommandPool commandPool), "vkCreateCommandPool");
        CommandBufferAllocateInfo cbInfo = new()
        {
            SType = StructureType.CommandBufferAllocateInfo,
            CommandPool = commandPool,
            Level = CommandBufferLevel.Primary,
            CommandBufferCount = 1,
        };
        CommandBuffer* cbPtr = stackalloc CommandBuffer[1];
        Check(_vk.AllocateCommandBuffers(_device, &cbInfo, cbPtr), "vkAllocateCommandBuffers");
        CommandBuffer cb = cbPtr[0];

        CommandBufferBeginInfo begin = new() { SType = StructureType.CommandBufferBeginInfo };
        Check(_vk.BeginCommandBuffer(cb, &begin));
        ClearValue* clears = stackalloc ClearValue[2];
        clears[0] = new ClearValue { Color = new ClearColorValue(0.05f, 0.06f, 0.08f, 1f) };
        clears[1] = new ClearValue { DepthStencil = new ClearDepthStencilValue(1f, 0) };
        RenderPassBeginInfo rpBegin = new()
        {
            SType = StructureType.RenderPassBeginInfo,
            RenderPass = renderPass,
            Framebuffer = framebuffer,
            RenderArea = new Rect2D(new Offset2D(0, 0), new Extent2D(Size, Size)),
            ClearValueCount = 2,
            PClearValues = clears,
        };
        _vk.CmdBeginRenderPass(cb, &rpBegin, SubpassContents.Inline);
        _vk.CmdBindPipeline(cb, PipelineBindPoint.Graphics, pipeline);

        DescriptorSet* bindSets = stackalloc DescriptorSet[3];
        bindSets[0] = sets[0];
        bindSets[1] = sets[1];
        bindSets[2] = sets[2];
        _vk.CmdBindDescriptorSets(cb, PipelineBindPoint.Graphics, pipelineLayout, 0, 3, bindSets, 0, null);

        Camera camera = BuildCamera(min, max, yawDeg, pitchDeg, distance);
        Matrix4x4* pushData = stackalloc Matrix4x4[2];
        pushData[0] = camera.ModelView;
        pushData[1] = camera.ProjectionModelView;
        _vk.CmdPushConstants(cb, pipelineLayout, ShaderStageFlags.VertexBit, 0, (uint)(sizeof(Matrix4x4) * 2), pushData);

        ulong offset = 0;
        _vk.CmdBindVertexBuffers(cb, 0, 1, &vertexBuffer, &offset);
        _vk.CmdDraw(cb, (uint)vertices.Count, 1, 0, 0);
        _vk.CmdEndRenderPass(cb);
        Check(_vk.EndCommandBuffer(cb));

        FenceCreateInfo fenceInfo = new() { SType = StructureType.FenceCreateInfo };
        Check(_vk.CreateFence(_device, &fenceInfo, null, out Fence fence), "vkCreateFence");
        SubmitInfo submit = new()
        {
            SType = StructureType.SubmitInfo,
            CommandBufferCount = 1,
            PCommandBuffers = &cb,
        };
        Check(_vk.QueueSubmit(_queue, 1, &submit, fence), "vkQueueSubmit");
        Check(_vk.WaitForFences(_device, 1, &fence, true, ulong.MaxValue), "vkWaitForFences");
        Check(_vk.DeviceWaitIdle(_device));

        _vk.GetImageSubresourceLayout(_device, colorImage,
            new ImageSubresource { AspectMask = ImageAspectFlags.ColorBit, MipLevel = 0, ArrayLayer = 0 },
            out SubresourceLayout layout);
        void* mapped;
        Check(_vk.MapMemory(_device, colorMemory, 0, Vk.WholeSize, 0, &mapped), "vkMapMemory");
        byte[] result = new byte[Size * Size * 4];
        byte* src = (byte*)mapped + layout.Offset;
        for (int y = 0; y < Size; y++)
        {
            new ReadOnlySpan<byte>(src + (nint)y * (nint)layout.RowPitch, Size * 4)
                .CopyTo(result.AsSpan(y * Size * 4));
        }
        _vk.UnmapMemory(_device, colorMemory);

        _ = depthMemory;
        _ = depthImage;
        return result;
    }

    private static byte[] BuildUniforms(List<(int Offset, float Value)> overrides)
    {
        // 1036 bytes, 34 members (预览图着色器汇总.md §2). Only the values the standard shader needs
        // for a lit preview are filled in; the rest stay zero until the layout is confirmed.
        byte[] ubo = new byte[1036];
        WriteVec3(ubo, 64, new Vector3(0.62f, 0.72f, 0.32f));
        WriteVec3(ubo, 80, new Vector3(0, 0, 1));
        WriteVec3(ubo, 96, new Vector3(0.9f, 0.95f, 1f));
        WriteVec3(ubo, 112, new Vector3(1f, 0.98f, 0.94f));
        WriteVec3(ubo, 128, new Vector3(1f, 1f, 1f));
        WriteVec3(ubo, 208, new Vector3(0, 0, 1));
        WriteVec3(ubo, 224, new Vector3(1f, 1f, 1f));
        WriteVec3(ubo, 240, new Vector3(1f, 1f, 1f));
        WriteVec4(ubo, 160, new Vector4(1f, 0.98f, 0.94f, 1f));
        WriteVec4(ubo, 176, new Vector4(0.2f, 0.22f, 0.26f, 1f));
        WriteVec4(ubo, 192, new Vector4(0, 0, 1, 0));
        WriteVec4(ubo, 272, new Vector4(1f, 1f, 1f, 1f));
        WriteVec4(ubo, 288, new Vector4(1f, 1f, 1f, 1f));
        ubo[1024] = 1;
        foreach ((int offset, float value) in overrides)
        {
            if (offset >= 0 && offset + 4 <= ubo.Length) BitConverter.GetBytes(value).CopyTo(ubo, offset);
        }
        return ubo;
    }

    private static void WriteVec3(byte[] buffer, int offset, Vector3 value)
    {
        BitConverter.GetBytes(value.X).CopyTo(buffer, offset);
        BitConverter.GetBytes(value.Y).CopyTo(buffer, offset + 4);
        BitConverter.GetBytes(value.Z).CopyTo(buffer, offset + 8);
    }

    private static void WriteVec4(byte[] buffer, int offset, Vector4 value)
    {
        BitConverter.GetBytes(value.X).CopyTo(buffer, offset);
        BitConverter.GetBytes(value.Y).CopyTo(buffer, offset + 4);
        BitConverter.GetBytes(value.Z).CopyTo(buffer, offset + 8);
        BitConverter.GetBytes(value.W).CopyTo(buffer, offset + 12);
    }

    private readonly record struct Camera(Matrix4x4 ModelView, Matrix4x4 ProjectionModelView);

    private static Camera BuildCamera(Vector3 min, Vector3 max, float yawDeg, float pitchDeg, float distanceScale)
    {
        Vector3 center = (min + max) * 0.5f;
        float radius = (max - min).Length() * 0.5f;
        float distance = radius * distanceScale;

        float yaw = yawDeg * MathF.PI / 180f;
        float pitch = pitchDeg * MathF.PI / 180f;
        // The exported model keeps Aerofly's Z-up frame, so the camera orbits in XY and lifts on Z.
        Vector3 eye = center + new Vector3(
            MathF.Cos(pitch) * MathF.Cos(yaw),
            MathF.Cos(pitch) * MathF.Sin(yaw),
            MathF.Sin(pitch)) * distance;

        Matrix4x4 view = Matrix4x4.CreateLookAt(eye, center, Vector3.UnitZ);
        Matrix4x4 proj = Matrix4x4.CreatePerspectiveFieldOfView(
            MathF.PI / 5f, 1f, MathF.Max(0.01f, radius * 0.01f), radius * 12f);
        return new Camera(view, view * proj);
    }

    // ---------------------------------------------------------------- helpers

    private static void Check(Result result, string what = "vk call")
    {
        if (result != Result.Success) throw new InvalidOperationException($"{what} failed: {result}");
    }

    private static uint FindMemoryType(uint mask, MemoryPropertyFlags wanted)
    {
        PhysicalDeviceMemoryProperties props;
        _vk.GetPhysicalDeviceMemoryProperties(_physical, &props);
        for (uint i = 0; i < props.MemoryTypeCount; i++)
        {
            if ((mask & (1u << (int)i)) == 0) continue;
            if ((props.MemoryTypes[(int)i].PropertyFlags & wanted) == wanted) return i;
        }
        throw new InvalidOperationException("no suitable memory type");
    }

    private static VkBuffer CreateBuffer(ulong size, BufferUsageFlags usage, out DeviceMemory memory)
    {
        BufferCreateInfo info = new()
        {
            SType = StructureType.BufferCreateInfo,
            Size = size,
            Usage = usage,
            SharingMode = SharingMode.Exclusive,
        };
        Check(_vk.CreateBuffer(_device, &info, null, out VkBuffer buffer), "vkCreateBuffer");
        _vk.GetBufferMemoryRequirements(_device, buffer, out MemoryRequirements req);
        MemoryAllocateInfo alloc = new()
        {
            SType = StructureType.MemoryAllocateInfo,
            AllocationSize = req.Size,
            MemoryTypeIndex = FindMemoryType(req.MemoryTypeBits,
                MemoryPropertyFlags.HostVisibleBit | MemoryPropertyFlags.HostCoherentBit),
        };
        Check(_vk.AllocateMemory(_device, &alloc, null, out memory), "vkAllocateMemory");
        Check(_vk.BindBufferMemory(_device, buffer, memory, 0), "vkBindBufferMemory");
        return buffer;
    }

    private static void WriteArray<T>(DeviceMemory memory, T[] data, ulong bytes) where T : unmanaged
    {
        void* mapped;
        Check(_vk.MapMemory(_device, memory, 0, bytes, 0, &mapped), "vkMapMemory");
        fixed (T* src = data) System.Buffer.MemoryCopy(src, mapped, (long)bytes, (long)bytes);
        _vk.UnmapMemory(_device, memory);
    }

    private static void WriteBytes(DeviceMemory memory, byte[] data)
    {
        void* mapped;
        Check(_vk.MapMemory(_device, memory, 0, (ulong)data.Length, 0, &mapped), "vkMapMemory");
        fixed (byte* src = data) System.Buffer.MemoryCopy(src, mapped, data.Length, data.Length);
        _vk.UnmapMemory(_device, memory);
    }

    private static Image CreateColorTarget(out DeviceMemory memory, out ImageView view)
    {
        ImageCreateInfo info = new()
        {
            SType = StructureType.ImageCreateInfo,
            ImageType = ImageType.Type2D,
            Format = Format.R8G8B8A8Unorm,
            Extent = new Extent3D(Size, Size, 1),
            MipLevels = 1,
            ArrayLayers = 1,
            Samples = SampleCountFlags.Count1Bit,
            Tiling = ImageTiling.Linear,
            Usage = ImageUsageFlags.ColorAttachmentBit,
            SharingMode = SharingMode.Exclusive,
            InitialLayout = ImageLayout.Undefined,
        };
        Check(_vk.CreateImage(_device, &info, null, out Image image), "vkCreateImage");
        _vk.GetImageMemoryRequirements(_device, image, out MemoryRequirements req);
        MemoryAllocateInfo alloc = new()
        {
            SType = StructureType.MemoryAllocateInfo,
            AllocationSize = req.Size,
            MemoryTypeIndex = FindMemoryType(req.MemoryTypeBits,
                MemoryPropertyFlags.HostVisibleBit | MemoryPropertyFlags.HostCoherentBit),
        };
        Check(_vk.AllocateMemory(_device, &alloc, null, out memory), "vkAllocateMemory");
        Check(_vk.BindImageMemory(_device, image, memory, 0), "vkBindImageMemory");
        view = CreateView(image, Format.R8G8B8A8Unorm, ImageAspectFlags.ColorBit);
        return image;
    }

    private static Image CreateDepthTarget(out DeviceMemory memory, out ImageView view)
    {
        ImageCreateInfo info = new()
        {
            SType = StructureType.ImageCreateInfo,
            ImageType = ImageType.Type2D,
            Format = Format.D32Sfloat,
            Extent = new Extent3D(Size, Size, 1),
            MipLevels = 1,
            ArrayLayers = 1,
            Samples = SampleCountFlags.Count1Bit,
            Tiling = ImageTiling.Optimal,
            Usage = ImageUsageFlags.DepthStencilAttachmentBit,
            SharingMode = SharingMode.Exclusive,
            InitialLayout = ImageLayout.Undefined,
        };
        Check(_vk.CreateImage(_device, &info, null, out Image image), "vkCreateImage");
        _vk.GetImageMemoryRequirements(_device, image, out MemoryRequirements req);
        MemoryAllocateInfo alloc = new()
        {
            SType = StructureType.MemoryAllocateInfo,
            AllocationSize = req.Size,
            MemoryTypeIndex = FindMemoryType(req.MemoryTypeBits, MemoryPropertyFlags.DeviceLocalBit),
        };
        Check(_vk.AllocateMemory(_device, &alloc, null, out memory), "vkAllocateMemory");
        Check(_vk.BindImageMemory(_device, image, memory, 0), "vkBindImageMemory");
        view = CreateView(image, Format.D32Sfloat, ImageAspectFlags.DepthBit);
        return image;
    }

    private static ImageView CreateView(Image image, Format format, ImageAspectFlags aspect)
    {
        ImageViewCreateInfo info = new()
        {
            SType = StructureType.ImageViewCreateInfo,
            Image = image,
            ViewType = ImageViewType.Type2D,
            Format = format,
            SubresourceRange = new ImageSubresourceRange
            {
                AspectMask = aspect,
                BaseMipLevel = 0,
                LevelCount = 1,
                BaseArrayLayer = 0,
                LayerCount = 1,
            },
        };
        Check(_vk.CreateImageView(_device, &info, null, out ImageView view), "vkCreateImageView");
        return view;
    }

    private static ImageView CreateTexture(byte[] rgba, int width, int height)
    {
        int side = 1;
        ImageCreateInfo info = new()
        {
            SType = StructureType.ImageCreateInfo,
            ImageType = ImageType.Type2D,
            Format = Format.R8G8B8A8Unorm,
            Extent = new Extent3D((uint)width, (uint)height, 1),
            MipLevels = 1,
            ArrayLayers = 1,
            Samples = SampleCountFlags.Count1Bit,
            Tiling = ImageTiling.Linear,
            Usage = ImageUsageFlags.SampledBit,
            SharingMode = SharingMode.Exclusive,
            InitialLayout = ImageLayout.Undefined,
        };
        Check(_vk.CreateImage(_device, &info, null, out Image image), "vkCreateImage");
        _vk.GetImageMemoryRequirements(_device, image, out MemoryRequirements req);
        MemoryAllocateInfo alloc = new()
        {
            SType = StructureType.MemoryAllocateInfo,
            AllocationSize = req.Size,
            MemoryTypeIndex = FindMemoryType(req.MemoryTypeBits,
                MemoryPropertyFlags.HostVisibleBit | MemoryPropertyFlags.HostCoherentBit),
        };
        Check(_vk.AllocateMemory(_device, &alloc, null, out DeviceMemory memory), "vkAllocateMemory");
        Check(_vk.BindImageMemory(_device, image, memory, 0), "vkBindImageMemory");
        _vk.GetImageSubresourceLayout(_device, image,
            new ImageSubresource { AspectMask = ImageAspectFlags.ColorBit, MipLevel = 0, ArrayLayer = 0 },
            out SubresourceLayout layout);
        void* mapped;
        Check(_vk.MapMemory(_device, memory, 0, Vk.WholeSize, 0, &mapped), "vkMapMemory");
        for (int y = 0; y < height; y++)
        {
            new ReadOnlySpan<byte>(rgba, y * width * 4, width * 4)
                .CopyTo(new Span<byte>((byte*)mapped + layout.Offset + (nint)y * (nint)layout.RowPitch, width * 4));
        }
        _vk.UnmapMemory(_device, memory);
        return CreateView(image, Format.R8G8B8A8Unorm, ImageAspectFlags.ColorBit);
    }

    private static Sampler CreateSampler()
    {
        SamplerCreateInfo info = new()
        {
            SType = StructureType.SamplerCreateInfo,
            MagFilter = Filter.Linear,
            MinFilter = Filter.Linear,
            MipmapMode = SamplerMipmapMode.Linear,
            AddressModeU = SamplerAddressMode.Repeat,
            AddressModeV = SamplerAddressMode.Repeat,
            AddressModeW = SamplerAddressMode.Repeat,
            MaxLod = 0,
        };
        Check(_vk.CreateSampler(_device, &info, null, out Sampler sampler), "vkCreateSampler");
        return sampler;
    }

    private static ShaderModule LoadShader(string path) => LoadShaderFromBytes(File.ReadAllBytes(path), path);

    private static ShaderModule LoadShaderFromBytes(byte[] code, string label)
    {
        fixed (byte* p = code)
        {
            ShaderModuleCreateInfo info = new()
            {
                SType = StructureType.ShaderModuleCreateInfo,
                CodeSize = (nuint)code.Length,
                PCode = (uint*)p,
            };
            Check(_vk.CreateShaderModule(_device, &info, null, out ShaderModule module), "vkCreateShaderModule " + label);
            return module;
        }
    }

    private static DescriptorSetLayout CreateSetLayout(DescriptorSetLayoutBinding* bindings, uint count)
    {
        DescriptorSetLayoutCreateInfo info = new()
        {
            SType = StructureType.DescriptorSetLayoutCreateInfo,
            BindingCount = count,
            PBindings = bindings,
        };
        Check(_vk.CreateDescriptorSetLayout(_device, &info, null, out DescriptorSetLayout layout), "vkCreateDescriptorSetLayout");
        return layout;
    }

    private static DescriptorSetLayoutBinding BufferBinding(uint binding, ShaderStageFlags stages) => new()
    {
        Binding = binding,
        DescriptorType = DescriptorType.UniformBuffer,
        DescriptorCount = 1,
        StageFlags = stages,
    };

    private static DescriptorSetLayoutBinding ImageBinding(uint binding, ShaderStageFlags stages) => new()
    {
        Binding = binding,
        DescriptorType = DescriptorType.CombinedImageSampler,
        DescriptorCount = 1,
        StageFlags = stages,
    };
}
