using System;

namespace TeacherApp.Services;

public interface ICaptureProvider : IDisposable
{
	string Name { get; }

	bool Initialize(int adapterIndex = 0, int outputIndex = 0);

	bool CaptureFrame(out nint buffer, out int size, out int width, out int height, int timeoutMs = 100);

	bool CaptureFrameWithCrop(out nint buffer, out int size, out int width, out int height, int cropX, int cropY, int cropW, int cropH, int timeoutMs = 100);

	void Cleanup();
}
