@preconcurrency import AVFoundation
import SwiftUI
import CuebotKit

/// The camera, reporting a usable QR code first.
struct QRScannerView: UIViewControllerRepresentable {
    let accepts: (String) -> Bool
    let onCode: (String) -> Void

    static var isAvailable: Bool { AVCaptureDevice.default(for: .video) != nil }

    func makeUIViewController(context: Context) -> ScannerController {
        let controller = ScannerController()
        controller.onCode = onCode
        controller.accepts = accepts
        return controller
    }

    func updateUIViewController(_ controller: ScannerController, context: Context) {}

    final class ScannerController: UIViewController, AVCaptureMetadataOutputObjectsDelegate {
        var accepts: ((String) -> Bool)?
        var onCode: ((String) -> Void)?
        private let session = AVCaptureSession()
        private var preview: AVCaptureVideoPreviewLayer?
        private var reported = false

        override func viewDidLoad() {
            super.viewDidLoad()
            view.backgroundColor = .black
            guard let camera = AVCaptureDevice.default(for: .video), let input = try? AVCaptureDeviceInput(device: camera),
                  session.canAddInput(input) else { return }
            session.addInput(input)
            let output = AVCaptureMetadataOutput()
            guard session.canAddOutput(output) else { return }
            session.addOutput(output)
            output.setMetadataObjectsDelegate(self, queue: .main)
            output.metadataObjectTypes = [.qr]
            let preview = AVCaptureVideoPreviewLayer(session: session)
            preview.videoGravity = .resizeAspectFill
            view.layer.addSublayer(preview)
            self.preview = preview
        }

        override func viewDidLayoutSubviews() {
            super.viewDidLayoutSubviews()
            preview?.frame = view.bounds
        }

        override func viewWillAppear(_ animated: Bool) {
            super.viewWillAppear(animated)
            let session = session
            DispatchQueue.global(qos: .userInitiated).async { session.startRunning() }
        }

        override func viewWillDisappear(_ animated: Bool) {
            super.viewWillDisappear(animated)
            session.stopRunning()
        }

        nonisolated func metadataOutput(_ output: AVCaptureMetadataOutput, didOutput objects: [AVMetadataObject], from connection: AVCaptureConnection) {
            let codes = objects.compactMap { ($0 as? AVMetadataMachineReadableCodeObject)?.stringValue }
            MainActor.assumeIsolated {
                guard !reported, let code = codes.first(where: { accepts?($0) == true }) ?? codes.first else { return }
                reported = true
                onCode?(code)
                Task { @MainActor [weak self] in
                    try? await Task.sleep(for: .seconds(2))
                    self?.reported = false
                }
            }
        }
    }
}

struct Scanner: View {
    let height: CGFloat
    let accepts: (String) -> Bool
    let onCode: (String) -> Void
    @State private var permitted: Bool?

    var body: some View {
        Group {
            if permitted == true { QRScannerView(accepts: accepts, onCode: onCode).frame(height: height) }
            else if permitted == false { Text("Camera access is off. Choose a picture, paste a link or enter the details.") }
            else { ProgressView("Checking camera…") }
        }.task { permitted = await AVCaptureDevice.requestAccess(for: .video) }
    }
}
