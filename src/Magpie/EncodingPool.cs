namespace Magpie;

// Called on the UI dispatcher. An enqueue or limit change wakes the same pump.
internal sealed class EncodingPool {
    TaskCompletionSource wake=new(TaskCreationOptions.RunContinuationsAsynchronously);
    Task? pump;
    public int Active {get;private set;}
    public bool Running=>pump is {IsCompleted:false};
    public Task Completion=>pump??Task.CompletedTask;
    public Task Start(Func<int> limit,Func<Task?> next){
        if(Running){wake.TrySetResult();return pump!;}
        return pump=Run(limit,next);
    }
    async Task Run(Func<int> limit,Func<Task?> next){
        await Task.Yield();
        var work=new List<Task>();
        try{
            while(true){
                if(wake.Task.IsCompleted)wake=new(TaskCreationOptions.RunContinuationsAsynchronously);
                while(work.Count<Math.Clamp(limit(),1,4)&&next() is Task task){
                    work.Add(task);Active=work.Count;
                }
                if(work.Count==0)return;
                await Task.WhenAny(work.Append(wake.Task));
                foreach(var done in work.Where(x=>x.IsCompleted).ToArray()){
                    work.Remove(done);Active=work.Count;
                    await done;
                }
            }
        }finally{
            await Task.WhenAll(work);Active=0;
        }
    }
}
