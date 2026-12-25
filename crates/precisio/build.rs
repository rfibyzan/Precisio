//! Puts the icon, the manifest and the version into the .exe.

fn main() {
    println!("cargo::rerun-if-changed=resources");
    winresource::WindowsResource::new()
        .set_icon("resources/Precisio.ico")
        .set_manifest_file("resources/precisio.manifest")
        .set("FileDescription", "Precisio")
        .set("ProductName", "Precisio")
        .set("OriginalFilename", "Precisio.exe")
        .set_language(0x0409)
        .compile()
        .expect("rc.exe of the Windows SDK compiles the resources");
}
