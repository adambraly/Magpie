namespace Magpie;

internal sealed class ReviewSession {
    public ReviewPreview Preview {get;}=new();
    public bool Working {get;private set;}

    public async Task<RemovalResult> Remove(Action<bool> setEnabled,Func<Task<RemovalResult>> remove){
        if(Working)throw new InvalidOperationException("Removal already in progress.");
        try{
            Working=true;
            setEnabled(false);
            Preview.Cancel();
            return await remove();
        }finally{
            Working=false;
            setEnabled(true);
        }
    }
}

// Each preview pane (or recycled thumbnail) has one request at a time.
// All changes happen on the dispatcher. The loader owns the source until
// its read has finished, even if the row disappears while the read is running.
internal sealed class ReviewPreview {
    CancellationTokenSource? current;

    public void Cancel(){
        var previous=current;
        current=null;
        previous?.Cancel();
    }

    public async Task Load<T>(int delayMs,Func<CancellationToken,Task<T>> read,Action<T> show,Action? failed=null){
        Cancel();
        using var request=new CancellationTokenSource();
        current=request;
        var token=request.Token;
        T result;
        try{
            await Task.Delay(delayMs,token);
            result=await read(token);
        }catch(Exception){
            if(!token.IsCancellationRequested)failed?.Invoke();
            return;
        }finally{
            if(current==request)current=null;
        }
        if(!token.IsCancellationRequested)show(result);
    }
}
