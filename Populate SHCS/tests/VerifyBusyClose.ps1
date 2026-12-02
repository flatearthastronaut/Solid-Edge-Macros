# Exercise the same reentrant close that can arrive while Progress pumps UI messages.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$path=Join-Path (Split-Path $PSScriptRoot) 'Compiled Executables\PopulateSHCS-v1.1.exe'
$type=[Reflection.Assembly]::LoadFrom($path).GetType('PopulateSHCS.MainWindow',$true)
$run=$type.GetMethod('Run',[Reflection.BindingFlags]'NonPublic,Instance')
$cancel=$type.GetField('cancel',[Reflection.BindingFlags]'NonPublic,Instance')
foreach($closeRequested in @($false,$true)){
    $form=[Activator]::CreateInstance($type)
    try{
        $form.StartPosition='Manual';$form.Location=New-Object Drawing.Point(-30000,-30000);$form.ShowInTaskbar=$false
        $form.Show()
        $observed=@{cancel=$false;alive=$false}
        $action=[Action]{
            if($closeRequested){$form.Close()}else{
                $button=$type.GetField('stop',[Reflection.BindingFlags]'NonPublic,Instance').GetValue($form)
                $button.PerformClick()
            }
            $observed.cancel=$cancel.GetValue($form)
            $observed.alive=!$form.IsDisposed
        }
        $run.Invoke($form,@($action))
        if(!$observed.cancel -or !$observed.alive -or $form.IsDisposed -ne $closeRequested){
            throw "Incorrect window lifetime after cancellation (requested close=$closeRequested)."
        }
    }finally{$form.Dispose()}
}
'PASS Populate SHCS: Close waits for work to unwind and exits. Cancel keeps the same window available.'
