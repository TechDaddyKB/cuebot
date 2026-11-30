# Presses a button in a Cuebot window through UI Automation (Windows PowerShell). Used by the update proof only.
#   click.ps1 <process id> <the button's name in the XAML>
param([int]$ProcessId, [string]$Name)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$condition = New-Object System.Windows.Automation.AndCondition(
    (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $ProcessId)),
    (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $Name)))
$deadline = (Get-Date).AddSeconds(60)
while ((Get-Date) -lt $deadline) {
    $button = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
    if ($button -and $button.Current.IsEnabled) {
        $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        "Pressed '$($button.Current.Name)' ($Name)"
        exit 0
    }
    Start-Sleep -Milliseconds 500
}
"There is no button $Name that can be pressed in process $ProcessId"
exit 1
