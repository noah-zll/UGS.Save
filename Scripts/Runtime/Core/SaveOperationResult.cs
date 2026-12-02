//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System;

namespace UGS.Save
{
    /// <summary>
    /// 写存档结果。读操作失败时仍以异常形式抛出。
    /// </summary>
    public sealed class SaveOperationResult
    {
        public bool Success { get; private set; }

        public string Path { get; private set; }

        public long BytesWritten { get; private set; }

        public Exception Error { get; private set; }

        public static SaveOperationResult Ok(string path, long bytesWritten)
        {
            SaveOperationResult result = new SaveOperationResult();
            result.Success = true;
            result.Path = path;
            result.BytesWritten = bytesWritten;
            return result;
        }

        public static SaveOperationResult Fail(Exception error)
        {
            SaveOperationResult result = new SaveOperationResult();
            result.Success = false;
            result.Error = error;
            result.Path = string.Empty;
            return result;
        }

        public override string ToString()
        {
            if (Success)
            {
                return string.Format("Success: {0} ({1} bytes)", Path, BytesWritten);
            }

            return "Failed: " + (Error != null ? Error.Message : "unknown error");
        }
    }
}
